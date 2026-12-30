using System.Security.Cryptography;

namespace Issun.Core;

/// <summary>
/// Everything relay.py read from its .env, as one record. Persisted as JSON at
/// <see cref="Paths.SettingsFile"/> by <see cref="ISettingsStore"/>.
/// </summary>
public sealed record Settings
{
    // relay.py's DISCORD_CLIENT_ID was a setting until Nov 14, 2026. The
    // application ID is built in since (Discord.DiscordApplication.Listening), with no
    // field anywhere to change it, and a settings.json that still has
    // discordClientId is read as if it didn't. So is one with publicRead, relay.py's
    // PUBLIC_READ, which let anybody read GET /now-playing without the key until
    // the owner had it removed on Dec 30, 2026.

    /// <summary>
    /// RELAY_KEY: must match Ammy's Key field. Generated on first run. An empty
    /// key refuses every authenticated request. A receiver with no key set
    /// should be unreachable, not reachable by anyone.
    /// </summary>
    public string Key { get; init; } = "";

    /// <summary>
    /// RELAY_PORT. Tailscale Funnel proxies to localhost on this port. New
    /// settings choose a free one (SettingsStore.NewPort), and since Dec 16,
    /// 2026, only an edit to the settings file changes it.
    /// </summary>
    public int Port { get; init; } = 8787;

    /// <summary>STATUS_LINE. The line the compact member list shows: "name", "state" or "details".</summary>
    public string StatusLine { get; init; } = "state";

    /// <summary>SHOW_ALBUM. Off by default, because Discord renders large_text as both a tooltip and a visible third line.</summary>
    public bool ShowAlbum { get; init; }

    /// <summary>ART_MIN_SCORE: fuzzy-match floor. Deliberately low; 0 always takes the best match.</summary>
    public double ArtMinScore { get; init; } = 0.35;

    /// <summary>
    /// Whether Issun shares its log with the developer: null until the person
    /// has answered, "" for no, and for yes this copy's number, 16 random hex
    /// digits. The number tells one copy's logs from another's and says nothing
    /// about the person. A yes makes a new one, and a yes on top of a yes keeps
    /// the one there is.
    /// </summary>
    public string? ShareLogAs { get; init; }

    /// <summary><see cref="ShareLogAs"/> without the number: yes, no, or not answered yet.</summary>
    public bool? SharesLog() => ShareLogAs is null ? null : ShareLogAs.Length > 0;

    public Settings WithLogShared(bool share) => share == SharesLog() ? this
        : this with { ShareLogAs = share ? RandomNumberGenerator.GetHexString(16, lowercase: true) : "" };
}

/// <summary>
/// Live configuration for components that run continuously. Read per use,
/// never cached, because a regenerated key or a changed setting must apply to the next
/// request without a restart.
/// </summary>
public interface IConfig
{
    Settings Settings { get; }

    /// <summary>
    /// This PC's public address: https://&lt;tailscale dns name&gt;, or "" until
    /// Tailscale reports one. Never has a trailing slash. Needed for
    /// phone-uploaded artwork, since Discord's CDN fetches the image itself and
    /// can't reach 127.0.0.1. There was a Settings override (relay.py's
    /// PUBLIC_BASE) until Nov 13, 2026; the owner had it removed, and a
    /// settings.json that still has publicBase is read as if it didn't.
    /// </summary>
    string PublicBase { get; }

    /// <summary>This computer's name, as its own settings show it, or "" until the host has read it (Platform.DeviceName).</summary>
    string DeviceName { get; }
}

/// <summary>An <see cref="IConfig"/> whose values are simply assigned. The host owns one; tests make their own.</summary>
public sealed class MutableConfig : IConfig
{
    private Settings _settings;
    private string _detectedBase = "";
    private string _deviceName = "";

    public MutableConfig(Settings? settings = null) => _settings = settings ?? new Settings();

    public Settings Settings
    {
        get => Volatile.Read(ref _settings);
        set => Volatile.Write(ref _settings, value);
    }

    /// <summary>https://&lt;dns name&gt; from Tailscale, when known.</summary>
    public string DetectedPublicBase
    {
        get => Volatile.Read(ref _detectedBase);
        set => Volatile.Write(ref _detectedBase, (value ?? "").TrimEnd('/'));
    }

    public string PublicBase => DetectedPublicBase;

    public string DeviceName
    {
        get => Volatile.Read(ref _deviceName);
        set => Volatile.Write(ref _deviceName, value);
    }
}

public interface ISettingsStore
{
    Settings Current { get; }

    /// <summary>True when no settings file existed and this run created one (with a fresh key).</summary>
    bool CreatedOnThisRun { get; }

    /// <summary>Writes atomically (temp file + replace) and raises <see cref="Changed"/>.</summary>
    void Save(Settings settings);

    event Action<Settings>? Changed;
}
