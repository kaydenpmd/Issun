using Issun.Core.Artwork;
using Issun.Core.Discord;
using Issun.Core.Platform;
using Issun.Core.Presence;
using Issun.Core.Server;
using Issun.Core.State;

namespace Issun.Core.Host;

/// <summary>
/// The composition root: builds every module, wires them together, and gives
/// the window one object to talk to. What relay.py's main() did, plus the parts
/// relay.py left to a .env file, a Scheduled Task and a PowerShell window.
/// </summary>
public sealed class IssunHost : IIssunHost
{
    /// <summary>
    /// How often to try the port again while something else holds it. The usual
    /// culprit is relay.py still running from its Scheduled Task; retrying means
    /// stopping that task is enough, with no need to restart Issun afterwards.
    /// </summary>
    private static readonly TimeSpan PortRetryInterval = TimeSpan.FromSeconds(15);

    /// <summary>Tailscale's name and Funnel state rarely change; re-read them now and then anyway.</summary>
    private static readonly TimeSpan TailscaleInterval = TimeSpan.FromMinutes(10);

    /// <summary>
    /// How soon to look again while Tailscale is installed but not connected.
    /// At sign-in Issun can start minutes before Tailscale does: on Sept 24,
    /// 2026, it probed at 03:13:45 and saw NoState, Tailscale connected at
    /// 03:18:26, and the window went on saying it wasn't connected until the
    /// owner pressed Refresh, with the next scheduled look still three minutes
    /// off. A probe of a Tailscale that isn't running is one
    /// <c>tailscale status --json</c>, and TailscaleCli logs only what changed,
    /// so looking often costs little and logs nothing until something changes.
    /// </summary>
    internal static readonly TimeSpan TailscaleWaitingInterval = TimeSpan.FromSeconds(15);

    /// <summary>
    /// When to probe Tailscale next: soon while it's installed and not yet
    /// connected, the usual interval otherwise. Keyed on the connection, not on
    /// Funnel, so a PC that leaves Funnel off on purpose isn't probed every
    /// fifteen seconds forever; turning Funnel on from the window refreshes by
    /// itself.
    /// </summary>
    internal static TimeSpan NextTailscaleProbe(TailscaleStatus? status) =>
        status is { Installed: true, Running: false } ? TailscaleWaitingInterval : TailscaleInterval;

    /// <summary>How often to read this computer's name again, which its person can change while Issun runs.</summary>
    private static readonly TimeSpan DeviceNameInterval = TimeSpan.FromMinutes(10);

    /// <summary>
    /// Refreshes the window even when nothing arrives, so "quiet since" and the
    /// idle timeout show up without waiting for an event that a silent phone
    /// will never send.
    /// </summary>
    private static readonly TimeSpan HeartbeatInterval = TimeSpan.FromSeconds(5);

    private readonly IClock _clock;
    private readonly SettingsStore _store;
    private readonly MutableConfig _config;
    private readonly PhoneState _state;
    private readonly PhoneDiagnostics _diag;
    private readonly UptimeLog _uptime;
    private readonly NotifyingCheckins _checkins;
    private readonly ArtworkResolver _art;
    private readonly ActivityBuilder _builder;
    private readonly PresenceWorker _worker;
    private readonly RelayServer _server;
    // Null where Issun shares no log, which is on Linux.
    private readonly LogOutbox? _outbox;
    private readonly ITailscale _tailscale;
    private readonly DeviceName _deviceName = new(ProcessRunner.Instance);
#if WINDOWS
    // The Mac app starts at login through the Mac's login items, which its own
    // code turns on and off, so its receiver has no part in that.
    private readonly IAutostart _autostart;
#endif

    private CancellationTokenSource? _cts;
    private Task? _running;
    private TailscaleStatus? _tailscaleStatus;
    private bool _portFailureLogged;

    public event Action? Changed;

    public IssunHost(IClock? clock = null)
        : this(clock, LogOutbox.AddressFor(LogOutbox.SystemName), null) { }

    /// <summary>For the tests, which name another system's address and stand in for the receiver.</summary>
    internal IssunHost(IClock? clock, string? logAddress, HttpMessageHandler? logReceiver)
    {
        _clock = clock ?? SystemClock.Instance;

        Directory.CreateDirectory(Paths.ConfigDir);
        Directory.CreateDirectory(Paths.DataDir);
        Directory.CreateDirectory(Paths.ArtCache);

        MoveLegacyUptimeLog();

        _store = new SettingsStore(Paths.SettingsFile, PortProbe.IsFree);
        _config = new MutableConfig(Locked(_store.Current, logAddress is not null));

        if (logAddress is not null)
            _outbox = new LogOutbox(logAddress, Paths.SharedLog, () => _config.Settings.ShareLogAs, _clock, logReceiver);
        if (_config.Settings.SharesLog() == true)
            Log.UseOutbox(_outbox, soFar: true);

        _state = new PhoneState();
        _diag = new PhoneDiagnostics();
        _uptime = new UptimeLog(Paths.UptimeLog, _diag, _clock, _clock.Now);
        _checkins = new NotifyingCheckins(new CheckinProcessor(_state, _diag, _uptime, _clock), RaiseChanged);

        _art = new ArtworkResolver(_config, Paths.ArtCache);
        _builder = new ActivityBuilder(_config);
        _worker = new PresenceWorker(() => new DiscordIpcClient(), _state, _builder, _art, _uptime, _clock);
        _server = new RelayServer(_config, _checkins, _state, _diag, _art, _clock);

#if WINDOWS
        _tailscale = new TailscaleCli();
        _autostart = new Autostart();
#else
        // The Linux app is a Flatpak, which has no tailscale command, so it
        // reads tailscaled's socket instead.
        _tailscale = OperatingSystem.IsLinux() ? new TailscaleLocalApi() : new TailscaleCli();
#endif

        _worker.Changed += RaiseChanged;
        _server.Changed += RaiseChanged;
    }

    public HostSnapshot Snapshot
    {
        get
        {
            var now = _clock.Now;
            var (track, observedAt) = _state.Get();
            // The same rule the worker applies before building a payload, so the
            // window and Discord agree about when a track has gone stale.
            if (track is not null && now - observedAt > Timing.IdleTimeout)
                track = null;

            var last = _state.LastCheckinAt;
            var silent = last > 0 && now - last > Timing.GapThreshold;
            return new HostSnapshot
            {
                Track = track,
                ArtworkUrl = track is null ? null : _worker.CurrentArtworkUrl,
                Explicit = track is not null && TrackText.Explicit(track, _art),
                Activity = _worker.Current,
                LastCheckinAt = last,
                PhoneSilent = silent,
                PhoneVersion = _diag.PhoneVersion,
                SourceName = _diag.SourceName,
                Sources = last > 0 && !silent && _diag.SourceLabel is { } source ? [source] : [],
                DiagSummary = _diag.Latest is null ? "" : _diag.Summary().Full,
                Discord = _worker.Status,
                Server = _server.Status,
                Tailscale = _tailscaleStatus,
                PublicBase = _config.PublicBase,
            };
        }
    }

    public Settings Settings => _config.Settings;

    public bool FirstRun => _store.CreatedOnThisRun;

    public string DataFolder => Paths.DataDir;

    public async Task StartAsync(CancellationToken ct = default)
    {
        if (_cts is not null)
            throw new InvalidOperationException("Already started.");

        // The equivalent of relay.py's "[init] relay <version>". The first line
        // of every run says which build wrote the lines after it.
        Log.Write($"[init] {IssunInfo.Wire:public}");
        Log.Write($"[init] data in {Paths.DataDir}, settings in {Paths.ConfigDir}");

        _uptime.Line($"issun started");

#if WINDOWS
        try { _autostart.RepairIfMoved(); }
        catch (Exception ex) { Log.Write($"[autostart] could not check the startup entry: {ex:message}"); }

        // No installer, so the first run adds the Start menu entry one would have.
        new StartMenuShortcut().Ensure();
#endif

        _cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var token = _cts.Token;

        await Task.WhenAll(RefreshTailscaleAsync(), RefreshDeviceNameAsync(token));
        await TryStartServerAsync(token);

        _running = Task.WhenAll(
            Task.Run(() => _worker.RunAsync(token), CancellationToken.None),
            Task.Run(() => BackgroundAsync(token), CancellationToken.None),
            Task.Run(() => ShareLogAsync(token), CancellationToken.None));
    }

    /// <summary>Sends the log while it's shared (<see cref="LogOutbox.RunAsync"/>).</summary>
    internal Task ShareLogAsync(CancellationToken ct) => _outbox?.RunAsync(ct) ?? Task.CompletedTask;

    public async Task UpdateSettingsAsync(Settings updated)
    {
        // Only the settings file changes the port (Dec 16, 2026), so a save keeps
        // the port Issun started with, which the server listens on.
        updated = Locked(updated, _outbox is not null) with { Port = _config.Settings.Port };
        var problem = Validate(updated);
        if (problem is not null)
            throw new ArgumentException(problem);

        var previous = _config.Settings;
        // First, because a yes doesn't count while lines from before the last
        // no are left. It would send them.
        if (updated.SharesLog() == true && previous.SharesLog() != true)
            _outbox?.StartOver();
        _store.Save(updated);
        _config.Settings = updated;

        if (updated.Key != previous.Key)
            Log.Write($"[config] key changed ({updated.Key.Length} characters) — your source needs the new one");

        RaiseChanged();

        if (_outbox is null || updated.ShareLogAs == previous.ShareLogAs)
            return;
        // Issun asks while it's being set up, so the first yes covers this run
        // from its start. A yes after a no starts from here.
        var share = updated.SharesLog() == true;
        Log.UseOutbox(share ? _outbox : null, soFar: previous.ShareLogAs is null);
        Log.Write($"[log] sharing the log with the developer is {(share ? "on" : "off"):public}");
        if (share)
            _outbox.SendNow();
        else
            await _outbox.DeleteAsync();
    }

    public async Task<string> RegenerateKeyAsync()
    {
        var key = KeyGenerator.New();
        await UpdateSettingsAsync(_config.Settings with { Key = key });
        return key;
    }

    public async Task RefreshTailscaleAsync()
    {
        var port = _config.Settings.Port;
        TailscaleStatus status;
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            status = await _tailscale.ProbeAsync(port, timeout.Token);
        }
        catch (Exception ex)
        {
            Log.Write($"[tailscale] probe failed: {ex:message}");
            status = new TailscaleStatus(false, false, null, false, false, "Couldn't ask Tailscale for its status.");
        }

        // TailscaleCli logs whatever changed since its last probe, with the
        // tailnet masked, so nothing more is logged here.
        _tailscaleStatus = status;
        _config.DetectedPublicBase = status.PublicBase ?? "";
        RaiseChanged();
    }

    public async Task<(bool Ok, string Output)> EnableFunnelAsync()
    {
        Log.Write($"[tailscale] turning Funnel on for port {_config.Settings.Port} (requested from the window)");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        var result = await _tailscale.EnableFunnelAsync(_config.Settings.Port, timeout.Token);
        Log.Write($"[tailscale] funnel command {(result.Ok ? "succeeded" : "failed"):public}: {result.Output.Trim()}");
        await RefreshTailscaleAsync();
        return result;
    }

    public async Task<(bool Ok, string Output)> EnableUnattendedAsync()
    {
        Log.Write($"[tailscale] turning on Run unattended (requested from the window)");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var result = await _tailscale.EnableUnattendedAsync(timeout.Token);
        await RefreshTailscaleAsync();
        return result;
    }

    public async Task<TailscaleInstallResult> InstallTailscaleAsync()
    {
        Log.Write($"[tailscale] installing Tailscale with winget (requested from the window)");
        using var timeout = new CancellationTokenSource(TailscaleCli.InstallTimeout + TimeSpan.FromSeconds(30));
        var result = await _tailscale.InstallAsync(timeout.Token);
        Log.Write($"[tailscale] install {(result.Ok ? "finished" : result.WingetMissing ? "not started: no winget" : "failed"):public}");
        await RefreshTailscaleAsync();
        return result;
    }

#if WINDOWS
    public bool StartWithWindows
    {
        get
        {
            try { return _autostart.IsEnabled; }
            catch (Exception ex)
            {
                Log.Write($"[autostart] could not read the startup entry: {ex:message}");
                return false;
            }
        }
        set
        {
            if (value) _autostart.Enable();
            else _autostart.Disable();
            // Enable() says why and returns when it can't register this copy,
            // so this line is written only when Windows has the change.
            if (StartWithWindows == value)
                Log.Write($"[autostart] {(value ? "Issun will start with Windows" : "Issun will no longer start with Windows"):public}");
            RaiseChanged();
        }
    }
#endif

    public string UptimeSummary() => _uptime.Summarize();

    public async ValueTask DisposeAsync()
    {
        if (_cts is null)
            return;

        _cts.Cancel();
        try
        {
            if (_running is not null) await _running;
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Log.Write($"[init] shutdown error: {ex:message}"); }

        await _server.DisposeAsync();
        // Owns an HttpClient; disposing cancels lookups still in flight.
        _art.Dispose();
        (_tailscale as IDisposable)?.Dispose();
        _cts.Dispose();
        _cts = null;
        Log.Write($"[init] issun stopped");
    }

    private async Task RefreshDeviceNameAsync(CancellationToken ct) =>
        _config.DeviceName = await _deviceName.ReadAsync(ct);

    private async Task BackgroundAsync(CancellationToken ct)
    {
        var nextTailscale = DateTime.UtcNow + NextTailscaleProbe(_tailscaleStatus);
        var nextDeviceName = DateTime.UtcNow + DeviceNameInterval;
        var nextPortTry = DateTime.UtcNow + PortRetryInterval;

        while (!ct.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(HeartbeatInterval, ct);

                if (!_server.Status.Listening && DateTime.UtcNow >= nextPortTry)
                {
                    await TryStartServerAsync(ct);
                    nextPortTry = DateTime.UtcNow + PortRetryInterval;
                }

                if (DateTime.UtcNow >= nextTailscale)
                {
                    await RefreshTailscaleAsync();
                    nextTailscale = DateTime.UtcNow + NextTailscaleProbe(_tailscaleStatus);
                }

                if (DateTime.UtcNow >= nextDeviceName)
                {
                    await RefreshDeviceNameAsync(ct);
                    nextDeviceName = DateTime.UtcNow + DeviceNameInterval;
                }

                RaiseChanged();
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                Log.Write($"[init] background error: {ex:message}");
            }
        }
    }

    // StartAsync awaits it before BackgroundAsync starts, and BackgroundAsync
    // awaits each try, so two never run at once.
    private async Task TryStartServerAsync(CancellationToken ct)
    {
        try
        {
            if (_server.Status.Listening)
                return;
            await _server.StartAsync(_config.Settings.Port, ct);
            if (_portFailureLogged)
                Log.Write($"[http] port {_config.Settings.Port} came free; receiving again");
            _portFailureLogged = false;
        }
        catch (PortInUseException ex)
        {
            // The server logs each failure itself; this adds the one line that
            // says what happens next, once rather than every fifteen seconds.
            if (!_portFailureLogged)
                Log.Write($"[http] {ex:message} Retrying every {PortRetryInterval.TotalSeconds:0}s.");
            _portFailureLogged = true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Log.Write($"[http] receiver failed to start: {ex:message}");
        }
        finally
        {
            RaiseChanged();
        }
    }

    /// <summary>
    /// The check-in history used to be ammy-uptime.log. Move it to its new name
    /// once, before anything appends, so the history continues in one file.
    /// Only when the new file doesn't exist yet, so it never overwrites history.
    /// </summary>
    private static void MoveLegacyUptimeLog()
    {
        try
        {
            if (File.Exists(Paths.LegacyUptimeLog) && !File.Exists(Paths.UptimeLog))
            {
                File.Move(Paths.LegacyUptimeLog, Paths.UptimeLog);
                Log.Write($"[uptime] check-in history renamed to {Path.GetFileName(Paths.UptimeLog):public}");
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Write($"[uptime] could not rename {Paths.LegacyUptimeLog} to {Path.GetFileName(Paths.UptimeLog):public}: {ex:message}. "
                      + $"New entries go to the new file; the old one is untouched.");
        }
    }

    /// <summary>
    /// Settings the window no longer offers, pinned to the owner's choice
    /// (Sept 23, 2026): Discord's member list shows the artist, the card has no
    /// album line, and cover matching uses relay.py's default floor. Applied
    /// wherever settings enter the running app, at load and at Apply, so a
    /// hand-edited or relay-era settings.json can't turn them back on where
    /// nobody can see it.
    ///
    /// The answer about the log is one of them where Issun has no address for
    /// its logs, which is on Linux (<see cref="LogOutbox.AddressFor"/>). So an
    /// answer in a settings.json from a Windows PC goes with the next save.
    /// </summary>
    internal static Settings Locked(Settings s, bool sharesLog) => s with
    {
        StatusLine = "state",
        ShowAlbum = false,
        ArtMinScore = new Settings().ArtMinScore,
        ShareLogAs = sharesLog ? s.ShareLogAs : null,
    };

    private static string? Validate(Settings s)
    {
        if (s.Key.Length == 0)
            return "The key can't be empty. Without one, nothing could authenticate.";
        if (s.StatusLine is not ("name" or "state" or "details"))
            return "Status line must be name, state or details.";
        if (s.ArtMinScore is < 0 or > 1 || double.IsNaN(s.ArtMinScore))
            return "The art match threshold is between 0 and 1.";
        return null;
    }

    private void RaiseChanged()
    {
        try { Changed?.Invoke(); }
        catch (Exception ex) { Log.Write($"[init] a Changed handler threw: {ex:message}"); }
    }

    /// <summary>
    /// Tells the window about a push as soon as it arrives, rather than at the
    /// next heartbeat. The processor itself has no event; this wraps it.
    /// </summary>
    private sealed class NotifyingCheckins(ICheckinProcessor inner, Action changed) : ICheckinProcessor
    {
        public CheckinResult Accept(NowPlayingPush push)
        {
            var result = inner.Accept(push);
            changed();
            return result;
        }
    }
}
