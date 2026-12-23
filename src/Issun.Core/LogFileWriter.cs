using System.Collections.Concurrent;
using System.Globalization;
#if WINDOWS
using System.Security.AccessControl;
#endif
using System.Text;

namespace Issun.Core;

/// <summary>
/// Adds lines to a log file from one background thread, so a slow disk never
/// holds up the thread that logs, whether it's the window's, a request's or
/// the presence worker's. Tuner's Windows app writes its log the same way
/// (windows/src/Tuner/Platform/LogFile.cs in that repository), and Issun took
/// the design on Dec 11, 2026.
///
/// Each line is with Windows as soon as the thread writes it, so a crash loses
/// only what was still queued. <see cref="Log"/> waits for the queue
/// (<see cref="Written"/>) whenever Issun ends.
///
/// Past <c>maxBytes</c>, 5 MB in Issun, the file moves to .old and a new one
/// starts. One old file is kept.
/// </summary>
internal sealed class LogFileWriter : IDisposable
{
    public const long DefaultMaxBytes = 5 * 1024 * 1024;

    /// <summary>How long Issun waits for the queue at exit and at <see cref="Dispose"/>, as long as Tuner's log waits when it closes.</summary>
    internal static readonly TimeSpan Patience = TimeSpan.FromSeconds(2);

    // Lines, and the work WhenClosed was given, in the order they came.
    private readonly BlockingCollection<object> _queue = new();
    private readonly Thread _thread;
    private readonly Func<LogText, string> _form;
    private readonly long _maxBytes;
    private readonly Func<string>? _runLine;
    private bool _opened;

    /// <param name="form">Which of a line's two texts this file has.</param>
    /// <param name="maxBytes">The size past which the file moves to .old. Tests give a small one.</param>
    /// <param name="runLine">For the shared log: the line that names a run. Each run's lines start with it, and so does each new file.</param>
    public LogFileWriter(string filePath, Func<LogText, string> form, long maxBytes = DefaultMaxBytes, Func<string>? runLine = null)
    {
        FilePath = filePath;
        _form = form;
        _maxBytes = maxBytes;
        _runLine = runLine;
        _thread = new Thread(Run) { IsBackground = true, Name = "Issun log" };
        _thread.Start();
    }

    public string FilePath { get; }

    /// <summary>Where a full file goes.</summary>
    public string OldFilePath => FilePath + ".old";

    /// <summary>A line as the file has it: the local time to the second, two spaces, then the text.</summary>
    public static string Stamp(DateTime at, string text) =>
        at.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture) + "  " + text;

    /// <summary>Queues a line that <see cref="Stamp"/> made.</summary>
    public void Add(string line) => _queue.Add(line);

    /// <summary>Done once the file has every line queued before this call.</summary>
    public Task Written() => WhenClosed(() => { });

    /// <summary>
    /// Does <paramref name="work"/> on the writing thread once the file has
    /// every line queued before this call, with the file closed, so it can be
    /// moved or deleted. The next line opens it again.
    /// </summary>
    public Task WhenClosed(Action work)
    {
        var task = new Task(work, TaskCreationOptions.RunContinuationsAsynchronously);
        _queue.Add(task);
        return task;
    }

    /// <summary>Writes what's queued and closes the file, waiting two seconds at most. Nothing can be queued after it.</summary>
    public void Dispose()
    {
        _queue.CompleteAdding();
        _thread.Join(Patience);
    }

    private void Run()
    {
        StreamWriter? file = null;
        var lost = 0;
        Exception? failure = null;
        foreach (var item in _queue.GetConsumingEnumerable())
        {
            if (item is Task work)
            {
                Shut(ref file);
                work.RunSynchronously(TaskScheduler.Default);
                continue;
            }
            try
            {
                file ??= Open();
                if (lost > 0)
                {
                    LogText note = $"[log] {lost} {(lost == 1 ? "line" : "lines"):public} before this one couldn't be written to this file: {failure:message}";
                    file.WriteLine(Stamp(DateTime.Now, _form(note)));
                    lost = 0;
                }
                file.WriteLine((string)item);
                // Full, whoever filled it. The next line opens the file again,
                // and Open moves a full one aside first.
                if (file.BaseStream.Length > _maxBytes)
                    Shut(ref file);
            }
            catch (Exception ex)
            {
                // There's nowhere to report a file that can't be written. The
                // line is still in the window and in Log.Recent(), and the next
                // line tries the file again and says how many were lost. Any
                // exception, because one that ended this thread would end Issun.
                lost++;
                failure = ex;
                Shut(ref file);
            }
        }
        Shut(ref file);
    }

    /// <summary>Opens the file to add to, moving a full one aside first.</summary>
    private StreamWriter Open()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(FilePath))!);
        var info = new FileInfo(FilePath);
        try
        {
            if (info is { Exists: true } && info.Length > _maxBytes)
                File.Move(FilePath, OldFilePath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Something else has the file open and won't let it move. Lines go
            // on at the end of it, and the next open tries the move again.
        }
#if WINDOWS
        // Opened for appending and nothing else, so Windows puts every write at
        // the end of the file whoever else has added to it. Two copies of
        // Issun, such as a download installing itself and the copy it replaces,
        // then share the log line by line. With an ordinary write handle each
        // writes where it last left off, over the other's lines. Two writers
        // lost half of 10,000 lines that way in Tuner's test of Nov 29, 2026.
        var stream = info.Create(FileMode.Append, FileSystemRights.AppendData, FileShare.ReadWrite | FileShare.Delete,
            4096, FileOptions.None, null);
#else
        // .NET has no append-only open on the Mac: FileMode.Append finds the
        // end once, and then writes where it last left off. So the Mac's
        // receiver is the log's one writer, and the app sends its own lines
        // through the receiver while it runs.
        var stream = new FileStream(FilePath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete,
            4096, FileOptions.None);
#endif
        // AutoFlush: a line is with Windows as soon as it's written, and in one piece.
        var file = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)) { AutoFlush = true };
        if (_runLine is not null && (!_opened || stream.Length == 0))
            file.WriteLine(_runLine());
        _opened = true;
        return file;
    }

    private static void Shut(ref StreamWriter? file)
    {
        try
        {
            file?.Dispose();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Closing writes what the writer still held, which can fail as any write can.
        }
        file = null;
    }
}
