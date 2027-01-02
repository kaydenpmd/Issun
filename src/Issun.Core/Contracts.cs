using System.Text.Json.Nodes;

namespace Issun.Core;

// The seams between Issun's modules. Each module implements its interfaces in
// its own folder under src/Issun.Core; the host (IssunHost) wires them
// together. Behavior is ported from relay.py, which was in the Ammy repo's
// bridge/ folder until the owner retired it on Sept 25, 2026 (last changed at
// commit 3b7875c), and the doc comments below name the relay.py function each
// member replaces.
//
// Every implementation must be thread-safe: HTTP requests arrive on Kestrel's
// threads, the presence worker runs on its own loop, and the window reads
// snapshots from the UI thread.

// ───────────────────────── Phone state & check-ins ─────────────────────────

public interface IPhoneState
{
    /// <summary>
    /// relay.py's <c>state.get()</c>: the track Discord should show (null when
    /// the phone said it isn't playing) and when that reading *arrived*. That
    /// arrival time is the <c>observed_at</c> the playhead anchors to, never
    /// the current time. See "The playhead anchor is paired with the push's
    /// arrival time" in this repo's CLAUDE.md; it was the project's most expensive bug.
    /// </summary>
    (TrackInfo? Track, double UpdatedAt) Get();

    /// <summary>
    /// When the phone last checked in with an authorized push, whether that push
    /// was applied or dropped as out of order. 0 = never. Gap and silence
    /// detection measure this.
    /// </summary>
    double LastCheckinAt { get; }
}

public sealed record CheckinResult(bool Applied, string? DropReason);

public interface ICheckinProcessor
{
    /// <summary>
    /// Everything relay.py's do_POST did after authentication and JSON parsing:
    /// record the app version and diag snapshot, apply the track unless its seq
    /// says it is stale, and log any gap that just ended.
    ///
    /// Atomic with respect to other calls. relay.py was not, and on Sept 14, 2026
    /// two near-simultaneous pushes both read the same pre-gap "previous"
    /// check-in, so one 38-minute gap was logged twice, the second time with a
    /// verdict computed against the first push's uptime ("app restarted 3358s ->
    /// 3359s — it died"), which was wrong.
    /// </summary>
    CheckinResult Accept(NowPlayingPush push);
}

public interface IPhoneDiagnostics
{
    /// <summary>
    /// The source's version from app_version, clipped to 32 characters, as
    /// the window shows it, such as "2026.12.17-dev"; "unknown" until one
    /// arrives.
    /// </summary>
    string PhoneVersion { get; }

    /// <summary>
    /// <see cref="PhoneVersion"/> with the commit from app_commit in
    /// parentheses when the push sends one, such as "2026.12.17-dev (e4f5a6b)",
    /// for the logs, which tell two builds of one day apart.
    /// </summary>
    string PhoneVersionAndCommit { get; }

    /// <summary>What the source calls itself, from the latest push's app_name; null when it has none.</summary>
    string? SourceName { get; }

    /// <summary>The source and its device, such as "Ammy on iPhone", or as much of that as the latest push says; null when it says neither. People put their own names in a device's, so no log line has it.</summary>
    string? SourceLabel { get; }

    /// <summary>The most recent diag snapshot; null before the first.</summary>
    JsonObject? Latest { get; }

    /// <summary>When <see cref="Latest"/> arrived, unix seconds; 0 before the first.</summary>
    double LatestAt { get; }

    /// <summary>relay.py's <c>_diag_summary()</c>, same format character for character.</summary>
    LogText Summary();
}

public interface IUptimeLog
{
    string FilePath { get; }

    /// <summary>
    /// relay.py's <c>_log_line()</c>: "&lt;local ISO time&gt;  &lt;text&gt;  [issun 0.1.0 (12) / app 1.0 (80)]"
    /// appended to the file, and echoed to <see cref="Log"/> as "[uptime] &lt;text&gt;  &lt;tags&gt;".
    /// </summary>
    void Line(LogText text);

    /// <summary>relay.py's <c>note_silence()</c>. Called once per presence-worker tick with <see cref="IPhoneState.LastCheckinAt"/>.</summary>
    void NoteSilence(double lastSeen);

    /// <summary>relay.py's <c>print_summary()</c>, returned as text.</summary>
    string Summarize();
}

// ───────────────────────────────── Artwork ─────────────────────────────────

public enum ArtworkSource { None, StoreId, Uploaded, Search }

public sealed record ArtworkResult(string? Url, string MatchedAlbum, ArtworkSource Source)
{
    public static readonly ArtworkResult None = new(null, "", ArtworkSource.None);
}

/// <summary>Apple Music URLs from an exact store-ID lookup. Never from fuzzy search.</summary>
public sealed record CatalogLinks(string? Song, string? Artist, string? Album);

public interface IArtworkResolver
{
    /// <summary>
    /// build_payload's artwork chain, best first: exact store-ID lookup, then
    /// JPEG uploaded with this push, then JPEG uploaded earlier for this track, then
    /// fuzzy iTunes Search. Caches every answer, negative ones included, the way
    /// relay.py's _artwork_cache did. Logs every failure path. Never throws.
    /// </summary>
    Task<ArtworkResult> ResolveAsync(TrackInfo track, CancellationToken ct);

    /// <summary>Links from a store-ID lookup that has already run; null otherwise. Never performs a lookup.</summary>
    CatalogLinks? CachedLinks(string storeId);

    /// <summary>
    /// Cover URL from a store-ID lookup that has already run; null otherwise.
    /// Never performs a lookup. GET /now-playing uses this, and a GET must
    /// not be a way to make this machine issue outbound traffic.
    /// </summary>
    string? CachedArtwork(string storeId);

    /// <summary>
    /// What a store-ID lookup that has already run said about explicitness
    /// (iTunes' <c>trackExplicitness</c>): true for "explicit", false for
    /// "cleaned" or "notExplicit", null when it hasn't run, failed, or didn't
    /// say. Never performs a lookup, and never comes from fuzzy search.
    /// </summary>
    bool? CachedExplicit(string storeId);

    /// <summary>
    /// Absolute path for GET /art/&lt;name&gt;, or null unless <paramref name="name"/>
    /// is a .jpg directly inside the art cache and the file exists.
    /// </summary>
    string? UploadedArtPath(string name);
}

// ───────────────────────────────── Discord ─────────────────────────────────

/// <summary>
/// One Rich Presence activity, the fields relay.py handed to pypresence's
/// update(). Serialized onto the IPC wire by <see cref="IDiscordClient"/>.
/// </summary>
public sealed record DiscordActivity
{
    public required string Details { get; init; }
    public required string State { get; init; }

    /// <summary>2 = Listening, which renders "Listening to &lt;name&gt;".</summary>
    public int? Type { get; init; }

    /// <summary>
    /// The text after "Listening to", on the card and, with status display
    /// type 0, in the member list. Null leaves Discord to show the application's
    /// own name. The source chooses it, as <c>activity_name</c> (the owner,
    /// Nov 14, 2026: "i actually want to have the source decide what comes after
    /// 'listening to.'"); nothing in Issun sets it. Seen working on Nov 14, 2026:
    /// a name sent over the IPC pipe replaced the application's on the card
    /// header and in the member list.
    /// </summary>
    public string? Name { get; init; }

    /// <summary>0 = name, 1 = state, 2 = details: the line the compact member list shows.</summary>
    public int? StatusDisplayType { get; init; }

    /// <summary>Unix seconds, as relay.py sent them.</summary>
    public long? Start { get; init; }
    public long? End { get; init; }

    public string? LargeImage { get; init; }
    public string? LargeText { get; init; }
    public string? LargeUrl { get; init; }
    public string? DetailsUrl { get; init; }
    public string? StateUrl { get; init; }
}

public sealed record DiscordUser(string Id, string Username, string? GlobalName);

public class DiscordException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>No discord-ipc pipe to open. The Discord desktop app isn't running.</summary>
public sealed class DiscordUnavailableException(string message) : DiscordException(message);

/// <summary>Discord closed the handshake, for example with 4000 "Invalid Client ID". With the ID built in, that means Discord no longer has the application this build names.</summary>
public sealed class DiscordHandshakeException(int code, string message) : DiscordException(message)
{
    public int Code { get; } = code;
}

/// <summary>
/// Discord answered SET_ACTIVITY with an ERROR. The connection is fine; this
/// payload was refused. **Not a dead socket**. Tearing the connection down
/// re-sends the same payload forever. See "A rejected payload is not a dead
/// socket" in this repo's CLAUDE.md.
/// </summary>
public sealed class DiscordRejectedException(int code, string message) : DiscordException(message)
{
    public int Code { get; } = code;
}

/// <summary>The pipe broke or closed. Reconnect.</summary>
public sealed class DiscordConnectionLostException(string message, Exception? inner = null) : DiscordException(message, inner);

public interface IDiscordClient : IAsyncDisposable
{
    bool IsConnected { get; }

    /// <summary>
    /// Opens the first of \\.\pipe\discord-ipc-0..9 that answers and handshakes.
    /// Throws <see cref="DiscordUnavailableException"/> or <see cref="DiscordHandshakeException"/>.
    /// </summary>
    Task<DiscordUser?> ConnectAsync(string clientId, CancellationToken ct);

    /// <summary>
    /// SET_ACTIVITY; null clears. Throws <see cref="DiscordRejectedException"/> when
    /// Discord refuses the payload and <see cref="DiscordConnectionLostException"/>
    /// when the pipe is gone. Those two must stay distinct.
    /// </summary>
    Task SetActivityAsync(DiscordActivity? activity, CancellationToken ct);
}

public interface IActivityBuilder
{
    /// <summary>
    /// build_payload() minus the artwork lookup, which the caller has already
    /// done. <paramref name="observedAt"/> is when the reading arrived from the
    /// phone, <see cref="IPhoneState.Get"/>'s UpdatedAt, never now.
    /// </summary>
    DiscordActivity Build(TrackInfo track, double observedAt, ArtworkResult art, CatalogLinks? links);

    /// <summary>playhead.reset(): playback stopped, so the anchor is invalid.</summary>
    void Reset();

    /// <summary>_materially_different(): Start/End within 2 s of each other count as equal.</summary>
    bool MateriallyDifferent(DiscordActivity? next, DiscordActivity? previous);
}

public enum DiscordLinkState { Disconnected, Connecting, Connected }

/// <param name="User">Display name of the Discord account, when connected.</param>
/// <param name="Detail">Why it isn't connected, or the last refusal. The window shows it as-is.</param>
public sealed record DiscordStatus(DiscordLinkState State, string? User, string? Detail);

public interface IPresenceWorker
{
    /// <summary>Raised on the worker's thread whenever Status, Current or CurrentArtworkUrl changes, or a new track's artwork lookup completes.</summary>
    event Action? Changed;

    DiscordStatus Status { get; }

    /// <summary>The activity Discord last accepted; null when cleared or never set.</summary>
    DiscordActivity? Current { get; }

    /// <summary>
    /// Cover for the phone's current track, resolved even while Discord is
    /// unavailable so the window can show it. Null when none.
    /// </summary>
    string? CurrentArtworkUrl { get; }

    /// <summary>relay.py's rpc_worker loop. Returns when canceled; logs everything else and keeps running.</summary>
    Task RunAsync(CancellationToken ct);
}

// ────────────────────────────────── Server ─────────────────────────────────

/// <param name="Error">Why the receiver isn't listening, as the log has it. Null while it is, and while it starts.</param>
/// <param name="PortUnavailable">The port is the reason: another program has it, or Windows has reserved it. Another port fixes it.</param>
public sealed record ServerStatus(bool Listening, int Port, string? Error, bool PortUnavailable = false);

public sealed class PortInUseException(int port, Exception? inner = null)
    : Exception($"Another program is using port {port}.", inner)
{
    public int Port { get; } = port;
}

public interface IRelayServer : IAsyncDisposable
{
    event Action? Changed;

    ServerStatus Status { get; }

    /// <summary>Binds 127.0.0.1 only. The tunnel is the sole ingress. Throws <see cref="PortInUseException"/>.</summary>
    Task StartAsync(int port, CancellationToken ct);

    Task StopAsync();
}

// ───────────────────────────────── Platform ────────────────────────────────

/// <param name="Installed">tailscale.exe was found.</param>
/// <param name="Running">The daemon answered and this machine is logged in.</param>
/// <param name="DnsName">This machine's MagicDNS name, without the trailing dot.</param>
/// <param name="FunnelOn">Funnel is publishing something from this machine.</param>
/// <param name="FunnelTargetsPort">...and it proxies to localhost on Issun's port.</param>
/// <param name="Detail">What to tell the person when something is missing.</param>
/// <param name="Unattended">
/// Tailscale's "Run unattended" (ForceDaemon): it connects at boot, before
/// anyone signs in, instead of waiting for its tray app. Null when unknown.
/// Off, it cost Funnel three hours after the Sept 23, 2026, reboot.
/// </param>
public sealed record TailscaleStatus(
    bool Installed, bool Running, string? DnsName, bool FunnelOn, bool FunnelTargetsPort, string? Detail,
    bool? Unattended = null)
{
    public string? PublicBase => DnsName is { Length: > 0 } ? "https://" + DnsName.TrimEnd('.') : null;

    /// <summary>Funnel is on and sends this machine's whole address to Issun's port.</summary>
    public bool FunnelReachesIssun => FunnelOn && FunnelTargetsPort;
}

public interface ITailscale
{
    Task<TailscaleStatus> ProbeAsync(int port, CancellationToken ct);

    /// <summary>
    /// <c>tailscale funnel --bg --https=443 localhost:&lt;port&gt;</c>. --bg is
    /// needed, because without it Funnel dies with the shell and does not resume
    /// after a reboot. Only ever run because the person clicked a button.
    /// </summary>
    Task<(bool Ok, string Output)> EnableFunnelAsync(int port, CancellationToken ct);

    /// <summary><c>tailscale set --unattended</c>. Only ever run because the person clicked a button.</summary>
    Task<(bool Ok, string Output)> EnableUnattendedAsync(CancellationToken ct);

    /// <summary>
    /// Installs Tailscale with winget (<c>winget install --id Tailscale.Tailscale
    /// --exact</c>). The id, not the name, because "tailscale" matches four packages, and
    /// winget stops to ask which. Only ever run because the person clicked a button.
    /// </summary>
    Task<TailscaleInstallResult> InstallAsync(CancellationToken ct);
}

/// <param name="WingetMissing">winget couldn't be started at all, so the download page is the way in.</param>
public sealed record TailscaleInstallResult(bool Ok, bool WingetMissing, string Output);

public interface IAutostart
{
    bool IsEnabled { get; }

    /// <summary>Registers the running .exe to start at logon, in the tray.</summary>
    void Enable();

    void Disable();

    /// <summary>If enabled but pointing at a different path (the .exe moved), repoint it at this one.</summary>
    void RepairIfMoved();
}

// ─────────────────────────────────── Host ──────────────────────────────────

/// <summary>Everything the window shows, as one immutable read.</summary>
public sealed record HostSnapshot
{
    /// <summary>The phone's current track; null when it isn't playing or has gone quiet past the idle timeout.</summary>
    public TrackInfo? Track { get; init; }

    public string? ArtworkUrl { get; init; }

    /// <summary>Mark <see cref="Track"/> explicit; see <see cref="TrackText.Explicit"/>. False with no track.</summary>
    public bool Explicit { get; init; }

    /// <summary>What Discord is actually showing, per the worker.</summary>
    public DiscordActivity? Activity { get; init; }

    public double LastCheckinAt { get; init; }

    /// <summary>The phone had been checking in and has now been quiet for more than 90 s.</summary>
    public bool PhoneSilent { get; init; }

    public string PhoneVersion { get; init; } = "unknown";

    /// <summary>What the source calls itself, such as "Ammy"; null when it sends no name.</summary>
    public string? SourceName { get; init; }

    /// <summary>The sources checking in now, such as "Ammy on iPhone", for the list under Status. One that says nothing about itself isn't here.</summary>
    public IReadOnlyList<string> Sources { get; init; } = [];
    public string DiagSummary { get; init; } = "";

    public DiscordStatus Discord { get; init; } = new(DiscordLinkState.Disconnected, null, null);
    public ServerStatus Server { get; init; } = new(false, 8787, null);
    public TailscaleStatus? Tailscale { get; init; }

    /// <summary>The effective PUBLIC_BASE, "" when unknown.</summary>
    public string PublicBase { get; init; } = "";

    /// <summary>What goes in Ammy's Endpoint field.</summary>
    public string? EndpointUrl => PublicBase.Length > 0 ? PublicBase + "/now-playing" : null;
}

public interface IIssunHost : IAsyncDisposable
{
    /// <summary>Raised on any thread when anything in <see cref="Snapshot"/> may have changed.</summary>
    event Action? Changed;

    HostSnapshot Snapshot { get; }

    Settings Settings { get; }

    /// <summary>No settings existed before this run; a key was just generated.</summary>
    bool FirstRun { get; }

    Task StartAsync(CancellationToken ct = default);

    /// <summary>
    /// Saves, then applies, a yes or a no to sharing the log included. The port
    /// stays the one Issun started with, because only the settings file changes it.
    /// </summary>
    Task UpdateSettingsAsync(Settings updated);

    /// <summary>Replaces the key and returns it. Ammy stops being accepted until its Key field is updated.</summary>
    Task<string> RegenerateKeyAsync();

    Task RefreshTailscaleAsync();

    Task<(bool Ok, string Output)> EnableFunnelAsync();

    /// <summary>Turns on Tailscale's Run unattended, then re-probes.</summary>
    Task<(bool Ok, string Output)> EnableUnattendedAsync();

    /// <summary>Installs Tailscale with winget, then re-probes.</summary>
    Task<TailscaleInstallResult> InstallTailscaleAsync();

#if WINDOWS
    bool StartWithWindows { get; set; }
#endif

    string UptimeSummary();

    /// <summary>%LOCALAPPDATA%\Issun, for an "Open log folder" button.</summary>
    string DataFolder { get; }
}
