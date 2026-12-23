using System.Text.Json;

namespace Issun.Core.Receiver;

/// <summary>One line from the app, as <see cref="ReceiverLoop"/> reads it.</summary>
/// <param name="Op">What to do: log, settings, newKey, refreshTailscale, enableFunnel, uptimeSummary or quit.</param>
/// <param name="Id">Present when the app wants a reply.</param>
/// <param name="Line">log: the line to add to issun.log, written by the app, such as "[ui] ...".</param>
/// <param name="Shared">log: the same line without its private values. Without it, the whole line is private.</param>
/// <param name="PublicRead">settings: the new public read, when it changes. The port isn't a field, because only the settings file changes it, since Dec 16, 2026.</param>
/// <param name="ShareLog">settings: whether to share the log with the developer, when the person changes it.</param>
public sealed record ReceiverCommand(string Op, long? Id, string? Line, string? Shared, bool? PublicRead, bool? ShareLog)
{
    /// <summary>Throws <see cref="JsonException"/> for a line that isn't a command.</summary>
    public static ReceiverCommand Parse(string line)
    {
        using var document = JsonDocument.Parse(line);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
            throw new JsonException("a command is a JSON object");
        if (!root.TryGetProperty("op", out var op) || op.ValueKind != JsonValueKind.String)
            throw new JsonException("a command has an \"op\"");

        return new ReceiverCommand(op.GetString()!, Long(root, "id"), Text(root, "line"), Text(root, "shared"), Flag(root, "publicRead"), Flag(root, "shareLog"));
    }

    // A field of the wrong kind counts as missing, so a bad value never stops the receiver.

    private static long? Long(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var n) ? n : null;

    private static string? Text(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static bool? Flag(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? value.GetBoolean()
            : null;
}

/// <summary>The events <see cref="ReceiverLoop"/> sends the app, as JSON.</summary>
public static class ReceiverEvents
{
    /// <summary>
    /// Issun's own sentences, as a window shows them. GNOME's and KDE's rules
    /// ask for curly quotes and apostrophes (the interface-text rulebook, Dec
    /// 18, 2026), so on Linux the receiver curls the straight ones in its
    /// sentences. Windows and the Mac show them as they are.
    /// </summary>
    public static string? Prose(string? text) => text is null || !OperatingSystem.IsLinux() ? text : Curl(text);

    /// <summary>A quote mark after a space, a bracket or nothing opens; any other closes, as an apostrophe does.</summary>
    internal static string Curl(string text)
    {
        var chars = text.ToCharArray();
        for (var i = 0; i < chars.Length; i++)
        {
            var opens = i == 0 || char.IsWhiteSpace(chars[i - 1]) || chars[i - 1] is '(' or '[' or '\u201C' or '\u2018';
            chars[i] = chars[i] switch
            {
                '\'' => opens ? '\u2018' : '\u2019',
                '"' => opens ? '\u201C' : '\u201D',
                var c => c,
            };
        }
        return new string(chars);
    }

    /// <summary>Which receiver this is, the log it writes, for Open Log, and the settings file, which the advice for a taken port names. The first line it sends.</summary>
    public static void Hello(Utf8JsonWriter w, bool firstRun)
    {
        w.WriteString("event", "hello");
        w.WriteString("version", IssunInfo.Version);
        w.WriteString("commit", IssunInfo.Commit);
        w.WriteNumber("process", Environment.ProcessId);
        w.WriteBoolean("firstRun", firstRun);
        w.WriteString("logFile", Log.FilePath);
        w.WriteString("settingsFile", Paths.SettingsFile);
    }

    /// <summary>The settings the app shows. The key is among them, so the app never logs this line.</summary>
    public static void Settings(Utf8JsonWriter w, Settings settings)
    {
        w.WriteString("event", "settings");
        w.WriteString("key", settings.Key);
        w.WriteNumber("port", settings.Port);
        w.WriteBoolean("publicRead", settings.PublicRead);
        // null until the person has answered.
        w.WritePropertyName("shareLog");
        if (settings.SharesLog() is { } shares) w.WriteBooleanValue(shares);
        else w.WriteNullValue();
    }

    /// <summary>
    /// Everything the menu and the Settings window show. The track's words are
    /// the ones Discord is sent, with relay.py's defaults for a missing title
    /// or artist, as on the Windows window's now-playing card.
    /// </summary>
    public static void Snapshot(Utf8JsonWriter w, HostSnapshot s)
    {
        w.WriteString("event", "snapshot");

        if (s.Track is { } track)
        {
            w.WriteStartObject("track");
            w.WriteString("title", TrackText.Title(track));
            w.WriteString("artist", TrackText.Artist(track));
            w.WriteString("album", TrackText.Album(track));
            w.WriteEndObject();
        }
        else
        {
            w.WriteNull("track");
        }
        w.WriteString("artworkUrl", s.ArtworkUrl);
        w.WriteBoolean("explicit", s.Explicit);

        w.WriteNumber("lastCheckinAt", s.LastCheckinAt);
        w.WriteBoolean("phoneSilent", s.PhoneSilent);
        w.WriteString("phoneVersion", s.PhoneVersion);
        w.WriteString("sourceName", s.SourceName);
        w.WriteString("diagSummary", s.DiagSummary);

        w.WriteStartObject("discord");
        w.WriteString("state", s.Discord.State switch
        {
            DiscordLinkState.Connected => "connected",
            DiscordLinkState.Connecting => "connecting",
            _ => "disconnected",
        });
        w.WriteString("detail", Prose(s.Discord.Detail));
        w.WriteEndObject();

        w.WriteStartObject("server");
        w.WriteBoolean("listening", s.Server.Listening);
        w.WriteNumber("port", s.Server.Port);
        w.WriteString("error", Prose(s.Server.Error));
        w.WriteBoolean("portUnavailable", s.Server.PortUnavailable);
        w.WriteEndObject();

        if (s.Tailscale is { } t)
        {
            w.WriteStartObject("tailscale");
            w.WriteBoolean("installed", t.Installed);
            w.WriteBoolean("running", t.Running);
            w.WriteString("dnsName", t.DnsName);
            w.WriteBoolean("funnelOn", t.FunnelOn);
            w.WriteBoolean("funnelTargetsPort", t.FunnelTargetsPort);
            w.WriteString("detail", Prose(t.Detail));
            w.WriteEndObject();
        }
        else
        {
            w.WriteNull("tailscale");
        }

        w.WriteString("endpointUrl", s.EndpointUrl);
    }
}
