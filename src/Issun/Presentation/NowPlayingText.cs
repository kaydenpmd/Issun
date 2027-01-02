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
    /// The Status card's words for the sources listed under it. The owner's
    /// (Jan 1, 2027), with Windows' capitals: "i think i want it to just say
    /// "Status / Connected" if it's just connected to one device".
    /// </summary>
    public static string Connected(int sources) => sources > 1 ? $"Connected to {sources} devices" : "Connected";
}
