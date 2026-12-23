namespace Issun.Core;

/// <param name="Text">The line in full.</param>
/// <param name="Shared">The line without its private values.</param>
public sealed record LogEntry(DateTime At, string Text, string Shared);

/// <summary>
/// Issun's equivalent of relay.py's <c>print()</c>. Every module writes
/// "[tag] message" lines through here, the same shape relay.log used, so a
/// line reads the same whichever program wrote it.
///
/// Silent failure is the Ammy project's recurring bug. Three separate times a
/// failure path returned nothing and logged nothing, and the empty log read as
/// "working". Every failure path in Issun writes a line.
///
/// A line goes to the window, to <see cref="Recent"/> and to a test's capture
/// on the thread that writes it. The file gets it from a background thread
/// (<see cref="LogFileWriter"/>), and <see cref="Flush"/> waits for that.
/// </summary>
public static class Log
{
    private const int RecentCapacity = 500;

    private static readonly object Gate = new();
    private static readonly Queue<LogEntry> RecentEntries = new();
    private static readonly AsyncLocal<List<string>?> CaptureTarget = new();
    private static LogFileWriter? _file;
    private static LogOutbox? _outbox;

    /// <summary>Raised on the writing thread. Handlers must not block.</summary>
    public static event Action<LogEntry>? Written;

    public static string? FilePath
    {
        get { lock (Gate) return _file?.FilePath; }
    }

    /// <summary>
    /// Also add every line to <paramref name="path"/>, moving the file to .old
    /// past 5 MB. Called once, as Issun starts.
    /// </summary>
    public static void UseFile(string path)
    {
        lock (Gate)
            _file = new LogFileWriter(path, line => line.Full);
        // Every way Issun ends raises ProcessExit, so the lines still queued
        // are written first. The Windows app ends through Environment.Exit
        // (App.Shutdown). The Mac's receiver returns from Main, or calls
        // Environment.Exit from its SIGTERM handler, because since .NET 10 a
        // SIGTERM alone raises no ProcessExit. A fatal crash ends the process
        // without it and calls Flush itself.
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Flush();
    }

    /// <summary>
    /// Also add every line to the copy for the developer, or stop, with null.
    /// </summary>
    /// <param name="soFar">Start it with the lines this run has written already, the last 500 at most.</param>
    internal static void UseOutbox(LogOutbox? outbox, bool soFar)
    {
        lock (Gate)
        {
            _outbox = outbox;
            if (soFar)
                foreach (var entry in RecentEntries)
                    outbox?.Add(entry);
        }
    }

    public static void Write(LogText line)
    {
        var entry = new LogEntry(DateTime.Now, line.Full, line.Shared);

        lock (Gate)
        {
            RecentEntries.Enqueue(entry);
            while (RecentEntries.Count > RecentCapacity)
                RecentEntries.Dequeue();
            // Queued inside the lock, so the file has the lines in the order
            // Recent() has them.
            _file?.Add(LogFileWriter.Stamp(entry.At, entry.Text));
            _outbox?.Add(entry);
        }

        if (CaptureTarget.Value is { } capture)
            lock (capture) capture.Add(entry.Text);
        System.Diagnostics.Debug.WriteLine(entry.Text);

        try { Written?.Invoke(entry); }
        catch { /* a broken subscriber must not break logging */ }
    }

    /// <summary>Waits until both files have every line written before this call, two seconds at most.</summary>
    public static void Flush()
    {
        LogFileWriter? file;
        LogOutbox? outbox;
        lock (Gate) (file, outbox) = (_file, _outbox);
        Task.WaitAll([file?.Written() ?? Task.CompletedTask, outbox?.Written() ?? Task.CompletedTask], LogFileWriter.Patience);
    }

    /// <summary>The most recent lines, oldest first.</summary>
    public static IReadOnlyList<LogEntry> Recent()
    {
        lock (Gate) return RecentEntries.ToArray();
    }

    /// <summary>
    /// For tests: collects lines written from the current async flow (and
    /// anything it starts with Task.Run) until disposed. Lines from other tests
    /// running in parallel are not included, so "nothing was logged" is
    /// assertable. Lines written on threads the flow didn't start, such as
    /// Kestrel's request threads, aren't captured. Use Recent() there.
    /// </summary>
    public static LogCapture Capture() => new();

    public sealed class LogCapture : IDisposable
    {
        private readonly List<string> _lines = new();
        private readonly List<string>? _previous;

        internal LogCapture()
        {
            _previous = CaptureTarget.Value;
            CaptureTarget.Value = _lines;
        }

        public IReadOnlyList<string> Lines
        {
            get { lock (_lines) return _lines.ToArray(); }
        }

        public void Dispose() => CaptureTarget.Value = _previous;
    }
}
