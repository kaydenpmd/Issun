using System.Text.Json;

namespace Issun.Core.Receiver;

/// <summary>One line from the app, as <see cref="ReceiverLoop"/> reads it.</summary>
/// <param name="Op">What to do: log, settings, newKey, refreshTailscale, enableFunnel, uptimeSummary or quit.</param>
/// <param name="Id">Present when the app wants a reply.</param>
/// <param name="Line">log: the line to add to issun.log, written by the app, such as "[ui] ...".</param>
/// <param name="Port">settings: the new port, when it changes.</param>
/// <param name="PublicRead">settings: the new public read, when it changes.</param>
public sealed record ReceiverCommand(string Op, long? Id, string? Line, int? Port, bool? PublicRead)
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

        return new ReceiverCommand(op.GetString()!, Long(root, "id"), Text(root, "line"), Int(root, "port"), Flag(root, "publicRead"));
    }

    // A field of the wrong kind counts as missing, so a bad value never stops the receiver.

    private static long? Long(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var n) ? n : null;

    private static int? Int(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var n) ? n : null;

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
    /// <summary>Which receiver this is and which log it writes, for Open Log. The first line it sends.</summary>
    public static void Hello(Utf8JsonWriter w, bool firstRun)
    {
        w.WriteString("event", "hello");
        w.WriteString("version", IssunInfo.Version);
        w.WriteNumber("build", IssunInfo.Build);
        w.WriteString("commit", IssunInfo.Commit);
        w.WriteNumber("process", Environment.ProcessId);
        w.WriteBoolean("firstRun", firstRun);
        w.WriteString("logFile", Log.FilePath);
    }

    /// <summary>The settings the app shows. The key is among them, so the app never logs this line.</summary>
    public static void Settings(Utf8JsonWriter w, Settings settings)
    {
        w.WriteString("event", "settings");
        w.WriteString("key", settings.Key);
        w.WriteNumber("port", settings.Port);
        w.WriteBoolean("publicRead", settings.PublicRead);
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
        w.WriteString("user", s.Discord.User);
        w.WriteString("detail", s.Discord.Detail);
        w.WriteEndObject();

        w.WriteStartObject("server");
        w.WriteBoolean("listening", s.Server.Listening);
        w.WriteNumber("port", s.Server.Port);
        w.WriteString("error", s.Server.Error);
        w.WriteEndObject();

        if (s.Tailscale is { } t)
        {
            w.WriteStartObject("tailscale");
            w.WriteBoolean("installed", t.Installed);
            w.WriteBoolean("running", t.Running);
            w.WriteString("dnsName", t.DnsName);
            w.WriteBoolean("funnelOn", t.FunnelOn);
            w.WriteBoolean("funnelTargetsPort", t.FunnelTargetsPort);
            w.WriteString("detail", t.Detail);
            w.WriteEndObject();
        }
        else
        {
            w.WriteNull("tailscale");
        }

        w.WriteString("endpointUrl", s.EndpointUrl);
    }
}
