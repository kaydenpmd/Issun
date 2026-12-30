using Issun.Core;

namespace Issun.Presentation;

/// <summary>The words on the now-playing card.</summary>
public static class NowPlayingText
{
    // Defaults as relay.py's build_payload applied them, via TrackText, so the
    // window never shows a title Discord wouldn't have been sent. Discord's
    // two-character padding (U+2060) is not applied here, because it is invisible
    // anyway, and this card shows what the phone sent.
    public static string Title(TrackInfo t) => TrackText.Title(t);
    public static string Artist(TrackInfo t) => TrackText.Artist(t);

    /// <summary>
    /// "Source: Ammy 1.0 (97)", the source's name and number, no "version"
    /// (the owner's wording, Sept 23, 2026). "Source: 1.0 (97)" from a source
    /// that sends no name; null before it has said which build it is. Only
    /// the log uses it now. The card dropped the line on Nov 12, 2026.
    /// </summary>
    public static string? SourceVersion(string? sourceName, string phoneVersion) =>
        string.IsNullOrWhiteSpace(phoneVersion) || phoneVersion == "unknown" ? null
        : string.IsNullOrWhiteSpace(sourceName) ? $"Source: {phoneVersion}"
        : $"Source: {sourceName} {phoneVersion}";

    /// <summary>
    /// "Connected to Ammy on iPhone", or as much of that as the source says
    /// about itself; null when it says nothing.
    /// </summary>
    public static string? ConnectedTo(string? sourceName, string? device)
    {
        var name = string.Join(" on ", new[] { sourceName, device }.Where(part => !string.IsNullOrWhiteSpace(part)));
        return name.Length == 0 ? null : $"Connected to {name}";
    }
}
