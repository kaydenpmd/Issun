using System.Globalization;
using System.Security.Cryptography;
using Issun.Core.Platform;
using Issun.Core.State;

namespace Issun.Core.Demo;

/// <summary>
/// A pretend host for --demo and --screenshot: real songs (or, on the
/// owner's PC, songs from a list kept there; see DemoSongs), a phone that
/// checks in every five seconds, a Discord connection that drops and comes
/// back, and a phone that goes quiet once per loop. That covers every state the window
/// has to draw but one, cycling in about three minutes. The one is Issun before
/// anything has pushed to it, which --demo-phase 7 shows and keeps.
///
/// It receives nothing, sends nothing to Discord, runs no Tailscale commands,
/// touches no registry key and writes nothing to Issun's data folders. What it
/// does write is log lines, in the same "[tag] message" shapes the real host
/// uses, so the Log section has something realistic to show; the first one
/// says it is a demo.
///
/// Changed is raised from a timer thread, as the real host raises it from
/// Kestrel's and the presence worker's, so the window's marshaling onto the
/// dispatcher is exercised by the demo too.
///
/// The Windows app runs it with --demo, and the Mac's and Linux's receivers
/// with --demo, which is how every app's screenshots are taken.
/// </summary>
public sealed class DemoHost : IIssunHost
{
    private const double CheckinEvery = 5;
#if WINDOWS
    private const string DemoDnsName = "issun-pc.example-tailnet.ts.net";
#else
    // The Mac's and Linux's receivers are both made from Issun.Core's net10.0 build,
    // which has no symbol for either system, so the name is picked when it runs.
    private static readonly string DemoDnsName = OperatingSystem.IsLinux()
        ? "issun-linux.example-tailnet.ts.net"
        : "issun-mac.example-tailnet.ts.net";
#endif
    private const string DemoUser = "demo-user";
    // What the demo's phone reports. The window shows the version alone, and the log has the commit beside it.
    private const string DemoVersion = "2026.12.17-dev";
    private const string DemoCommit = "8291f46";

    private enum Kind { Play, Paused, PhoneQuiet, NoPushYet }

    private sealed record Phase(Kind Kind, double Length, int Track = -1, bool DiscordDrops = false);

    private sealed record DemoTrack(string Title, string Artist, string Album, double Duration, string? StoreId,
        bool Explicit = false, string? Cover = null);

    private static readonly Phase[] Script =
    [
        new(Kind.Play, 26, 0),
        new(Kind.Play, 26, 1),
        new(Kind.Paused, 10),
        new(Kind.Play, 30, 2, DiscordDrops: true),
        new(Kind.Play, 26, 3),
        new(Kind.PhoneQuiet, 14),
        new(Kind.Play, 26, 4),
        // Always last, because the loop leaves the last one out: a phone that has
        // checked in can't go back to it.
        new(Kind.NoPushYet, double.PositiveInfinity),
    ];

    private readonly object _gate = new();
    private readonly IClock _clock;
    private readonly DemoTrack[] _tracks;
    private readonly double _createdAt;
    private readonly int _startPhase;
    private Timer? _timer;
    private bool _disposed;

    private Settings _settings;
#if WINDOWS
    private bool _startWithWindows;
#endif
    private bool _funnelAsked;
    private TailscaleStatus _tailscale;
    private HostSnapshot _snapshot = new();

    private int _phase = -1;
    private double _phaseStart;
    private double _startElapsed;
    private double _lastCheckin;
    private double _observedAt;
    private double _observedElapsed;
    private int _appUptimeAtStart = 3554;
    private DiscordLinkState _discordWas = DiscordLinkState.Disconnected;
    private string? _activityWas;

    // Apple tells Ammy only "iPhone" or "iPad", so a third device is another app's.
    private static readonly string[] DemoSources =
    [
        "Ammy on iPhone", "Ammy on iPad", "Demo Player on MacBook Pro",
        "Demo Player on Work Laptop", "Demo Player on Steam Deck", "Demo Player on Living Room PC",
    ];

    private readonly string[] _sources;

    /// <param name="startPhase">Which step of the script to open on, from --demo-phase, for screenshotting one state.</param>
    /// <param name="tailscaleState">--demo-tailscale: 0 not installed, 1 not signed in, 2 Funnel and Run unattended off (the default), 3 both on.</param>
    /// <param name="sources">How many sources the list under Status has, from --demo-sources, 6 at most.</param>
    public DemoHost(IClock? clock = null, int startPhase = 0, int? tailscaleState = null, int sources = 1)
    {
        _sources = [.. DemoSources.Take(sources)];
        _clock = clock ?? SystemClock.Instance;
        _createdAt = _clock.Now;
        _startPhase = ((startPhase % Script.Length) + Script.Length) % Script.Length;
        _settings = new Settings { Key = NewKey() };
        // What Issun says when Funnel has never been set up, from the same code as
        // the real probe. On Linux the command has sudo, which a picture of the
        // Linux demo in CI run 51276805992 showed without.
        _tailscale = new TailscaleStatus(true, true, DemoDnsName, FunnelOn: false, FunnelTargetsPort: false,
            TailscaleCli.Assess(new TailscaleCli.FunnelConfig(), DemoDnsName, 8787).Detail, Unattended: OnWindows ? false : null);
        _tailscale = tailscaleState switch
        {
            0 => new TailscaleStatus(false, false, null, false, false, TailscaleCli.NotInstalledDetail),
            1 => new TailscaleStatus(true, false, null, false, false, TailscaleCli.DescribeBackendState("NeedsLogin")),
            3 => _tailscale with { FunnelOn = true, FunnelTargetsPort = true, Detail = null, Unattended = OnWindows ? true : null },
            _ => _tailscale,
        };

        // Real songs: the ones the owner offered for Issun's and Ammy's
        // pictures on Dec 16, 2026, and "i" by Kendrick Lamar. The one-character
        // title of "i" exposed Discord's two-character minimum, and the demo
        // keeps it to show that a title that short still lays out. This
        // repository is public and doesn't keep covers. A song list gives each
        // song its cover by its catalog ID (DemoSongs), as the list
        // tools/demo_songs.py fetches from Apple's catalog does in the Windows
        // sandbox. That script lists the same catalog IDs, so change a song in
        // both places. Without a list, the songs show the placeholder.
        _tracks =
        [
            new("Some Years", "GABUISLOST", "Bite Me", 157, "6785932399"),
            new("i", "Kendrick Lamar", "i - Single", 232, "1444846349"),
            // Explicit, so the demo shows the "E" after a title.
            new("Don't Chart", "Cardi B", "Grand Theft Auto VI: The Album", 164, "6812477308", Explicit: true),
            // No catalog ID, so no list gives it a cover and the placeholder has
            // something to draw. Its cuneiform title takes a fallback font.
            new("𒅐𒅨𒆙𒈙𒎑𒑧", "Hylen, Hatsune Miku & Aoide", "U (:1.0)", 147, null),
            new("Ubiquitous", "r-906, Mirin Sheeno, Hatsune Miku & Aoide", "U (:1.0)", 180, "6844090503"),
        ];

        // A song in the list with one of these songs' catalog IDs gives that
        // song its cover. On the owner's PC, songs picked at random from their
        // own list then take the plain songs' places, and the explicit one's
        // when the list has an explicit song. "i" and the song with no cover
        // stay, because they are there for their edge cases.
        var own = DemoSongs.LoadShuffled();
        DemoSongs.Song? Pull(Func<DemoSongs.Song, bool> fits)
        {
            var song = own.FirstOrDefault(fits);
            if (song is not null)
                own.Remove(song);
            return song;
        }
        for (var i = 0; i < _tracks.Length; i++)
        {
            if (_tracks[i].StoreId is { } id && Pull(s => s.StoreId == id) is { } same)
                _tracks[i] = _tracks[i] with { Cover = same.Cover };
        }
        DemoTrack? Take(Func<DemoSongs.Song, bool> fits) =>
            Pull(fits) is { } song ? new DemoTrack(song.Title, song.Artist, song.Album, song.Duration, song.StoreId, song.Explicit, song.Cover) : null;
        _tracks[0] = Take(_ => true) ?? _tracks[0];
        _tracks[2] = Take(s => s.Explicit) ?? _tracks[2];
        _tracks[4] = Take(_ => true) ?? _tracks[4];
    }

    public event Action? Changed;

    public HostSnapshot Snapshot { get { lock (_gate) return _snapshot; } }

    public Settings Settings { get { lock (_gate) return _settings; } }

    /// <summary>Always true, so setup opens by itself, as it does the first time Issun starts.</summary>
    public bool FirstRun => true;

    /// <summary>A temp folder, never Issun's real one. The demo must not leave files among the owner's logs.</summary>
    public static string Folder => Path.Combine(Path.GetTempPath(), "Issun demo");

    public string DataFolder => Folder;

#if WINDOWS
    public bool StartWithWindows
    {
        get { lock (_gate) return _startWithWindows; }
        set
        {
            lock (_gate) _startWithWindows = value;
            Log.Write($"[demo] start with Windows {(value ? "on" : "off")} (nothing registered: this is the demo)");
        }
    }
#endif

    /// <summary>Run unattended is Windows' alone, so the Mac's demo leaves it unknown, as the Mac's probe does.</summary>
    private static bool OnWindows => OperatingSystem.IsWindows();

    public Task StartAsync(CancellationToken ct = default)
    {
        Log.Write($"[demo] {IssunInfo.Wire} running on made-up data: nothing is received, and nothing is sent to Discord");
        Directory.CreateDirectory(DataFolder);
        // One tick now, so the first snapshot anyone reads already has a track
        // in it, because --screenshot renders straight after this returns.
        Tick();
        lock (_gate)
            _timer ??= new Timer(_ => Tick(), null, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
        return Task.CompletedTask;
    }

    public async Task UpdateSettingsAsync(Settings updated)
    {
        await Task.Delay(250);
        // As IssunHost, a save keeps the port.
        lock (_gate) _settings = updated with { Port = _settings.Port };
        Log.Write($"[demo] settings saved (in memory only)");
        Tick();
    }

    public async Task<string> RegenerateKeyAsync()
    {
        await Task.Delay(150);
        string key;
        lock (_gate)
        {
            key = NewKey();
            _settings = _settings with { Key = key };
        }
        Log.Write($"[demo] new key generated");
        Changed?.Invoke();
        return key;
    }

    public async Task RefreshTailscaleAsync()
    {
        await Task.Delay(700);
        Changed?.Invoke();
    }

    public async Task<(bool Ok, string Output)> EnableUnattendedAsync()
    {
        await Task.Delay(600);
        lock (_gate)
            _tailscale = _tailscale with { Unattended = true };
        Log.Write($"[demo] Run unattended turned on (pretend)");
        Tick();
        return (true, "");
    }

    public async Task<TailscaleInstallResult> InstallTailscaleAsync()
    {
        await Task.Delay(4000);
        lock (_gate)
            _tailscale = new TailscaleStatus(true, false, null, false, false, TailscaleCli.DescribeBackendState("NeedsLogin"));
        Log.Write($"[demo] Tailscale installed (pretend)");
        Tick();
        return new TailscaleInstallResult(true, false, "");
    }

    public async Task<(bool Ok, string Output)> EnableFunnelAsync()
    {
        await Task.Delay(1200);
        lock (_gate)
        {
            // The first press fails the way a tailnet that hasn't allowed Funnel
            // fails, link and all; the second succeeds.
            if (!_funnelAsked)
            {
                _funnelAsked = true;
                return (false,
                    "Funnel is not enabled on your tailnet.\n" +
                    "To enable, visit:\n\n" +
                    "         https://tailscale.com/kb/1223/funnel\n\n" +
                    "(Demo output. The real message links to your tailnet's admin page.)");
            }
            _tailscale = _tailscale with { FunnelOn = true, FunnelTargetsPort = true, Detail = null };
        }
        Log.Write($"[demo] Funnel turned on (pretend)");
        Tick();
        var port = Settings.Port.ToString(CultureInfo.InvariantCulture);
        return (true,
            $"Available on the internet:\n\nhttps://{DemoDnsName}/\n|-- proxy http://127.0.0.1:{port}\n\n" +
            "Funnel started and running in the background.");
    }

    public string UptimeSummary() =>
        """
        relay starts            : 14
        silences detected live  : 9
        gaps including downtime : 3

        phone-only gaps, by app build
          1.0 (45)
            count    : 1
            longest  : 00:02:37
            median   : 00:02:37
            total    : 00:02:37
          1.0 (80)
            count    : 2
            longest  : 00:01:46
            median   : 00:01:46
            total    : 00:03:12

        (Demo figures.)
        """.ReplaceLineEndings();

    public ValueTask DisposeAsync()
    {
        Timer? timer;
        lock (_gate)
        {
            _disposed = true;
            timer = _timer;
            _timer = null;
        }
        timer?.Dispose();
        return ValueTask.CompletedTask;
    }

    // ───────────────────────────────── the script ─────────────────────────────────

    private void Tick()
    {
        var lines = new List<string>();
        bool changed;
        lock (_gate)
        {
            if (_disposed)
                return;
            var now = _clock.Now;
            var before = _snapshot;
            if (_phase < 0)
                EnterPhase(_startPhase, now, lines);
            else if (now - _phaseStart >= Script[_phase].Length)
                EnterPhase((_phase + 1) % (Script.Length - 1), now, lines);
            Advance(now, lines);
            changed = !Equals(before, _snapshot);
        }
        foreach (var line in lines)
            Log.Write($"{line}");
        if (changed)
            Changed?.Invoke();
    }

    private void EnterPhase(int next, double now, List<string> lines)
    {
        var leaving = _phase >= 0 ? Script[_phase] : null;
        _phase = next;
        _phaseStart = now;
        var phase = Script[next];

        if (leaving?.Kind == Kind.PhoneQuiet)
        {
            var gap = now - _lastCheckin;
            var up = AppUptime(now);
            lines.Add(Uptime($"gap {Hms(gap)}  phone silent, relay up throughout, app stayed up " +
                             $"{up - (int)gap}s -> {up}s — the path failed, not the app, 3 pushes failed over {Hms(gap - 6)}"));
        }

        switch (phase.Kind)
        {
            case Kind.Play:
                // Start each song half a minute from its end, so the demo moves
                // through tracks quickly while what it builds for Discord keeps
                // real-looking lengths.
                _startElapsed = Math.Max(0, _tracks[phase.Track].Duration - phase.Length - 4);
                CheckIn(now, lines);
                break;
            case Kind.Paused:
                CheckIn(now, lines);
                break;
            case Kind.PhoneQuiet:
                // The real host only calls a phone quiet after 90 s without a
                // check-in; the demo skips the wait by backdating the last one.
                _lastCheckin = now - 92;
                lines.Add(Uptime($"phone stopped checking in  last seen {Clock(_lastCheckin)}  last state: {Diag(now)}"));
                break;
        }
    }

    private void Advance(double now, List<string> lines)
    {
        var phase = Script[_phase];
        var t = now - _phaseStart;

        if (phase.Kind is Kind.Play or Kind.Paused && now - _lastCheckin >= CheckinEvery)
            CheckIn(now, lines);

        var playing = phase.Kind == Kind.Play;
        var track = playing ? _tracks[phase.Track] : null;

        DiscordStatus discord;
        // Details worded as the presence worker words them.
        if (phase.DiscordDrops && t is >= 6 and < 16)
            discord = new(DiscordLinkState.Disconnected, null, "Discord isn't running. Open the Discord desktop app and Issun will connect by itself.");
        else if (phase.DiscordDrops && t is >= 16 and < 18)
            discord = new(DiscordLinkState.Connecting, null, null);
        else
            discord = new(DiscordLinkState.Connected, DemoUser, null);

        if (discord.State != _discordWas)
        {
            // The same lines the presence worker writes, word for word, so the
            // demo's Log section looks like the real one.
            if (_discordWas == DiscordLinkState.Connected && discord.State == DiscordLinkState.Disconnected)
            {
                lines.Add("[rpc] lost connection (the pipe closed)");
                lines.Add("[rpc] Discord not reachable (Could not find Discord installed and running on this machine.); retrying in 10s");
            }
            if (discord.State == DiscordLinkState.Connected)
                lines.Add("[rpc] connected to Discord");
            _discordWas = discord.State;
        }

        TrackInfo? info = null;
        DiscordActivity? intended = null;
        if (track is not null)
        {
            info = new TrackInfo
            {
                Title = track.Title,
                Artist = track.Artist,
                Album = track.Album,
                Duration = track.Duration,
                Elapsed = _observedElapsed,
                StoreId = track.StoreId,
                // As Ammy sends it: true or nothing.
                Explicit = track.Explicit ? true : null,
            };
            // What Discord would be sent, with the real builder's truncation of
            // each end.
            var anchor = _observedAt - _observedElapsed;
            intended = new DiscordActivity
            {
                Details = track.Title.Length < 2 ? track.Title + "⁠" : track.Title,
                State = track.Artist,
                Type = 2,
                StatusDisplayType = 1,
                Start = (long)Math.Truncate(anchor),
                End = (long)Math.Truncate(anchor + track.Duration),
                LargeImage = track.Cover is null ? null : "demo-cover",
            };
        }
        var activity = discord.State == DiscordLinkState.Connected ? intended : null;

        var label = activity?.Details;
        if (label != _activityWas)
        {
            lines.Add(label is null ? "[rpc] cleared" : $"[rpc] {label}");
            _activityWas = label;
        }

        _snapshot = new HostSnapshot
        {
            Track = info,
            ArtworkUrl = track?.Cover,
            Explicit = track?.Explicit ?? false,
            Activity = activity,
            LastCheckinAt = _lastCheckin,
            PhoneSilent = phase.Kind == Kind.PhoneQuiet,
            PhoneVersion = DemoVersion,
            SourceName = "Ammy",
            Sources = phase.Kind is Kind.NoPushYet or Kind.PhoneQuiet ? [] : _sources,
            DiagSummary = phase.Kind == Kind.NoPushYet ? "" : Diag(_lastCheckin),
            Discord = discord,
            Server = new ServerStatus(true, _settings.Port, null),
            Tailscale = _tailscale,
            PublicBase = _tailscale.PublicBase ?? "",
        };
    }

    private void CheckIn(double now, List<string> lines)
    {
        _lastCheckin = now;
        var phase = Script[_phase];
        if (phase.Kind == Kind.Play)
        {
            _observedAt = now;
            _observedElapsed = _startElapsed + (now - _phaseStart);
            lines.Add($"[demo] phone checked in: playing {_tracks[phase.Track].Title}");
        }
        else
        {
            lines.Add("[demo] phone checked in: not playing");
        }
    }

    private int AppUptime(double at) => _appUptimeAtStart + (int)(at - _createdAt);

    private string Diag(double at) =>
        "engine=yes want=yes route=BluetoothA2DPOutput resumes=1 fails=0 heals=0 cfg=0 routechg=1 int=0/0 " +
        "mem=19MB avail=2071MB availmin=2068MB memwarn=0 state=background lpm=no thermal=fair " +
        $"appup={AppUptime(at).ToString(CultureInfo.InvariantCulture)}s devup=31067s pushfail=0/0";

    private static string Uptime(string text) => $"[uptime] {text}  {UptimeLog.Tags(IssunInfo.WithCommit(DemoVersion, DemoCommit))}";

    private static string Hms(double seconds)
    {
        var total = (int)Math.Max(0, seconds);
        return string.Format(CultureInfo.InvariantCulture, "{0:00}:{1:00}:{2:00}", total / 3600, total % 3600 / 60, total % 60);
    }

    private static string Clock(double unixSeconds) =>
        UnixTime.ToLocal(unixSeconds).ToString("HH:mm:ss", CultureInfo.InvariantCulture);

    private static string NewKey() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(24)).Replace('+', '-').Replace('/', '_');
}
