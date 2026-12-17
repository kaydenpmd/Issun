using System.Text.Json;

namespace Issun.Core.Demo;

/// <summary>
/// A song list for the demo: songs.json, with each song's cover as a JPEG in
/// covers\ beside it. A song with the catalog ID of one of the demo's own
/// songs (DemoHost) gives it its cover, which this public repository doesn't
/// keep. The Windows sandbox fetches such a list from Apple's catalog as it
/// starts (tools/demo_songs.py) and names it in ISSUN_DEMO_SONGS. The Mac's
/// tests run without a list, because the Mac app shows only a song's title and
/// artist. On the owner's PC the list is %LOCALAPPDATA%\Issun demo songs,
/// picked from the owner's own listening and kept outside this repository (the
/// owner's choice, Nov 12, 2026: "On this PC only"), and its other songs take
/// some of the demo's places. Without a list, the demo's songs show the
/// placeholder.
///
/// songs.json is an array of { "title", "artist", "album", "duration"
/// (seconds), "storeId", "explicit", "cover" (a file name under covers\) }.
/// Covers become data URLs, so the demo itself fetches nothing.
/// </summary>
internal static class DemoSongs
{
    public sealed record Song(string Title, string Artist, string Album, double Duration, string? StoreId, bool Explicit, string? Cover);

    /// <summary>
    /// The list's folder. ISSUN_DEMO_SONGS names another, such as the list
    /// tools/demo_songs.py fetches, without touching the owner's list.
    /// </summary>
    public static string Folder =>
        Environment.GetEnvironmentVariable("ISSUN_DEMO_SONGS") is { Length: > 0 } folder ? folder :
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Issun demo songs");

    /// <summary>The list, shuffled; empty when there is none or it can't be read. Never throws.</summary>
    public static List<Song> LoadShuffled()
    {
        var path = Path.Combine(Folder, "songs.json");
        if (!File.Exists(path))
            return [];
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllBytes(path));
            var songs = new List<Song>();
            foreach (var e in doc.RootElement.EnumerateArray())
            {
                var title = Text(e, "title");
                var artist = Text(e, "artist");
                if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(artist))
                    continue;
                var duration = e.TryGetProperty("duration", out var d) && d.ValueKind == JsonValueKind.Number ? d.GetDouble() : 200;
                var isExplicit = e.TryGetProperty("explicit", out var x) && x.ValueKind == JsonValueKind.True;
                songs.Add(new Song(title, artist, Text(e, "album") ?? "", Math.Max(60, duration), Text(e, "storeId"),
                    isExplicit, Cover(Text(e, "cover"))));
            }
            Random.Shared.Shuffle(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(songs));
            Log.Write($"[demo] {songs.Count} songs from the list in {Folder}");
            return songs;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            Log.Write($"[demo] couldn't read the song list in {Folder}, so the demo's songs have no covers: {ex.Message}");
            return [];
        }
    }

    private static string? Text(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    /// <summary>The cover as a data URL, or null (the placeholder) when its file is missing.</summary>
    private static string? Cover(string? file)
    {
        if (string.IsNullOrWhiteSpace(file))
            return null;
        // Only a name under covers\, whatever the list says.
        var path = Path.Combine(Folder, "covers", Path.GetFileName(file));
        if (!File.Exists(path))
        {
            Log.Write($"[demo] no cover file {Path.GetFileName(file)} in the song list's covers folder");
            return null;
        }
        return "data:image/jpeg;base64," + Convert.ToBase64String(File.ReadAllBytes(path));
    }
}
