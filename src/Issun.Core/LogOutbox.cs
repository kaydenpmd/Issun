using System.Globalization;
using System.Text;

namespace Issun.Core;

/// <summary>
/// The copy of the log that goes to the developer once the person has said yes:
/// every line without its private values (<see cref="LogText.Shared"/>), in
/// shared.log beside issun.log. logs/NOTES.md in the apps repository says
/// what the apps send, how and when.
///
/// To send, what's waiting moves to shared.log.sending, and new lines go to a
/// new shared.log. Once the receiver has the moved file, Issun empties it.
/// Until then, each try adds the lines written since to its end. Every try
/// writes the file, so its date says when the last one was, after a restart too.
/// </summary>
internal sealed class LogOutbox
{
    /// <summary>This system's name, as a run's first line has it.</summary>
    internal static readonly string SystemName =
        OperatingSystem.IsWindows() ? "Windows" : OperatingSystem.IsMacOS() ? "macOS" : "Linux";

    /// <summary>
    /// Where a system's logs go. Issun for Linux has neither the question nor
    /// the switch, so there's no address for its logs, and without one the
    /// host makes no outbox.
    /// </summary>
    internal static string? AddressFor(string system) => system switch
    {
        "Windows" => "https://logs.kaydenpmd.net/issun/windows",
        "macOS" => "https://logs.kaydenpmd.net/issun/mac",
        _ => null,
    };

    /// <summary>
    /// What an outbox sends through when it isn't given anything else. The
    /// tests put one here that ends their run, so none of them can reach the
    /// receiver.
    /// </summary>
    internal static Func<HttpMessageHandler> DefaultHandler { get; set; } = NewHandler;

    /// <summary>The most that's sent. Past it, the oldest half goes. The receiver takes 1 MB.</summary>
    internal const int MaxBytes = 1_000_000;

    private const double Hour = 3600;

    private readonly string _address;
    private readonly Func<string?> _copy;
    private readonly IClock _clock;
    private readonly LogFileWriter _writer;
    private readonly HttpClient _http;
    private readonly string _sending;
    private readonly SemaphoreSlim _yes = new(0);

    // Lasts from a yes to the next no, which cancels it and then deletes the
    // files. A try that's under way stops there. Its work on the files runs on
    // the writer's thread, as the deletion does, and looks here first, so no
    // file comes back after a no. Nothing is sent again until StartOver has
    // deleted what was left and made a new one.
    private volatile CancellationTokenSource _sharing = new();

    // When the next try is due, in unix seconds.
    private double _next;

    /// <param name="address">Where the log goes (<see cref="AddressFor"/>).</param>
    /// <param name="copy">This copy's number while its log is shared (<see cref="Settings.ShareLogAs"/>).</param>
    /// <param name="handler">The tests' stand-in for the receiver.</param>
    public LogOutbox(string address, string path, Func<string?> copy, IClock clock, HttpMessageHandler? handler = null)
    {
        _address = address;
        _copy = copy;
        _clock = clock;
        _writer = new LogFileWriter(path, line => line.Shared, MaxBytes / 2, RunLine);
        _http = new HttpClient(handler ?? DefaultHandler()) { Timeout = TimeSpan.FromSeconds(30) };
        _sending = path + ".sending";
        // A file that isn't there has a date in 1601, so the first try is due at once.
        _next = new DateTimeOffset(File.GetLastWriteTimeUtc(_sending)).ToUnixTimeSeconds() + Hour;
        // What the last no couldn't delete.
        if (!Shares)
            _ = DeleteAsync();
    }

    /// <summary>
    /// What reaches the receiver. The log goes there and nowhere else, so an
    /// answer that names another address isn't followed.
    /// </summary>
    internal static SocketsHttpHandler NewHandler() => new() { AllowAutoRedirect = false };

    // Oldest first.
    private string[] Files => [_sending, _writer.OldFilePath, _writer.FilePath];

    // The ones that are there. Deleting a file fails when its folder isn't
    // there, and on a first run the log's folder may not be yet.
    private string[] Waiting => [.. Files.Where(File.Exists)];

    public void Add(LogEntry entry) => _writer.Add(LogFileWriter.Stamp(entry.At, entry.Shared));

    /// <inheritdoc cref="LogFileWriter.Written"/>
    public Task Written() => _writer.Written();

    /// <summary>
    /// While the log is shared, sends as Issun starts, 6 hours after a log that
    /// arrived and an hour after one that didn't. A try is never within an hour
    /// of the last one, even after a restart, so an Issun that crashes at every
    /// start can't use up what the receiver takes in a day. Only a yes doesn't
    /// wait (<see cref="SendNow"/>).
    /// </summary>
    public async Task RunAsync(CancellationToken ct)
    {
        while (true)
        {
            await _yes.WaitAsync(Wait(), ct);
            if (Shares)
                await SendAsync(ct);
        }
    }

    /// <summary>
    /// Before a yes is saved: deletes what the last no couldn't, so it never
    /// goes with the lines that come after the yes. While it can't be deleted
    /// this throws, and the yes doesn't count. It waits for the files, so no
    /// other change to the settings comes between it and the save.
    /// </summary>
    public void StartOver()
    {
        _writer.WhenClosed(DeleteWaiting).GetAwaiter().GetResult();
        _sharing = new CancellationTokenSource();
    }

    /// <summary>For a yes.</summary>
    public void SendNow() => _yes.Release();

    private bool Shares => !string.IsNullOrEmpty(_copy());

    /// <summary>How long until the next try. Without end while nothing is shared, and 6 hours at most when the clock was set back.</summary>
    internal TimeSpan Wait() =>
        Shares ? TimeSpan.FromSeconds(Math.Clamp(_next - _clock.Now, 0, 6 * Hour)) : Timeout.InfiniteTimeSpan;

    /// <summary>One try, which a no stops. True when the receiver has the log.</summary>
    internal async Task<bool> SendAsync(CancellationToken ct = default)
    {
        _next = _clock.Now + Hour;
        var sharing = _sharing.Token;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct, sharing);
        try
        {
            byte[] log = [];
            await _writer.WhenClosed(() =>
            {
                sharing.ThrowIfCancellationRequested();
                log = MoveAside();
            });
            using var answer = await _http.PostAsync(_address, new ByteArrayContent(log), stop.Token);
            if (answer.IsSuccessStatusCode)
            {
                await _writer.WhenClosed(() =>
                {
                    if (!sharing.IsCancellationRequested)
                        File.WriteAllBytes(_sending, []);
                });
                _next = _clock.Now + 6 * Hour;
                Log.Write($"[log] shared {log.Length} bytes of the log with the developer");
                return true;
            }
            Log.Write($"[log] couldn't share the log, trying again in an hour: the receiver answered {(int)answer.StatusCode}");
        }
        catch when (sharing.IsCancellationRequested)
        {
            Log.Write($"[log] stopped sending the log, because sharing it was turned off");
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            Log.Write($"[log] couldn't share the log, trying again in an hour: {ex:message}");
        }
        return false;
    }

    /// <summary>
    /// After a no: stops a try that's under way and deletes everything that
    /// still waits. The no is saved by then, so a file that can't be deleted is
    /// only logged. The next start tries again, and so does the next yes
    /// (<see cref="StartOver"/>).
    /// </summary>
    public async Task DeleteAsync()
    {
        _sharing.Cancel();
        try
        {
            await _writer.WhenClosed(DeleteWaiting);
        }
        catch (Exception ex)
        {
            Log.Write($"[log] couldn't delete the lines kept for the developer: {ex:message}");
        }
    }

    private void DeleteWaiting() => Array.ForEach(Waiting, File.Delete);

    /// <summary>Moves what's waiting to the file that's sent, and returns what that has in it.</summary>
    private byte[] MoveAside()
    {
        var log = Waiting.SelectMany(File.ReadAllBytes).ToArray();
        if (log.Length > MaxBytes)
        {
            var newerHalf = log.AsSpan(Array.IndexOf(log, (byte)'\n', log.Length - MaxBytes / 2) + 1);
            log = [.. Encoding.UTF8.GetBytes(RunLine() + Environment.NewLine), .. newerHalf];
        }
        File.WriteAllBytes(_sending, log);
        Array.ForEach(Files[1..], File.Delete);
        return log;
    }

    /// <summary>What names a run: the version, the copy's number, the system and the offset from UTC.</summary>
    private string RunLine() => string.Create(CultureInfo.InvariantCulture,
        $"==== Issun {IssunInfo.Version}-{IssunInfo.Commit}, copy {_copy()}, {SystemName} {Environment.OSVersion.Version.ToString(3)}, UTC{DateTimeOffset.Now:zzz}");
}
