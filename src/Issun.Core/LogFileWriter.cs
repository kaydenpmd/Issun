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
/// only what was still queued. <see cref="Flush"/> waits for the queue, and
/// <see cref="Log"/> calls it whenever Issun ends.
///
/// Past <c>maxBytes</c>, 5 MB in Issun, the file moves to .old and a new one
/// starts. One old file is kept.
/// </summary>
internal sealed class LogFileWriter : IDisposable
{
    public const long DefaultMaxBytes = 5 * 1024 * 1024;

    /// <summary>How long Issun waits for the queue at exit and at <see cref="Dispose"/>, as long as Tuner's log waits when it closes.</summary>
    internal static readonly TimeSpan Patience = TimeSpan.FromSeconds(2);

    // Lines, and the signals Flush waits on, in the order they came.
    private readonly BlockingCollection<object> _queue = new();
    private readonly Thread _thread;
    private readonly long _maxBytes;

    /// <param name="maxBytes">The size past which the file moves to .old. Tests give a small one.</param>
    public LogFileWriter(string filePath, long maxBytes = DefaultMaxBytes)
    {
        FilePath = filePath;
        _maxBytes = maxBytes;
        _thread = new Thread(Run) { IsBackground = true, Name = "Issun log" };
        _thread.Start();
    }

    public string FilePath { get; }

    /// <summary>A line as the file has it: the local time to the second, two spaces, then the text.</summary>
    public static string Stamp(DateTime at, string text) =>
        at.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture) + "  " + text;

    /// <summary>Queues a line that <see cref="Stamp"/> made.</summary>
    public void Add(string line) => _queue.Add(line);

    /// <summary>
    /// Waits until the file has every line queued before this call, for
    /// <paramref name="patience"/> at most. False when the time ran out first.
    /// </summary>
    public bool Flush(TimeSpan patience)
    {
        var written = new ManualResetEventSlim();
        _queue.Add(written);
        return written.Wait(patience);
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
        var reason = "";
        foreach (var item in _queue.GetConsumingEnumerable())
        {
            if (item is ManualResetEventSlim written)
            {
                written.Set();
                continue;
            }
            try
            {
                file ??= Open();
                if (lost > 0)
                {
                    var count = lost == 1 ? "1 line" : lost.ToString(CultureInfo.InvariantCulture) + " lines";
                    file.WriteLine(Stamp(DateTime.Now, $"[log] {count} before this one couldn't be written to this file: {reason}"));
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
                reason = ex.Message;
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
                File.Move(FilePath, FilePath + ".old", overwrite: true);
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
        return new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)) { AutoFlush = true };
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
