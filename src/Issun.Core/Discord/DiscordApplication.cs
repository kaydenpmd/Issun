namespace Issun.Core.Discord;

/// <summary>
/// The Discord applications Issun connects as, the same for every install (the
/// owner, Nov 14, 2026: "embed application id and distribute it to everybody",
/// and "don't expose a field anywhere to change the application id"). Discord
/// shows only one activity of each application on a profile, so the owner made
/// one for each activity type an app can set (Dec 18, 2026), and all four can
/// show at once.
///
/// The IDs aren't in this repository, because Discord's Developer Terms say an
/// application ID may not be embedded in an open source project. The build
/// stamps them into Issun.Core's assembly metadata from
/// discord-applications.props (Issun.Core.csproj) and stops if any is missing.
///
/// An application's own name only shows when a source sends no
/// <c>activity_name</c>. Issun passes that on as the activity's name, which
/// Discord shows after "Listening to" in its place (see ActivityBuilder).
/// </summary>
public static class DiscordApplication
{
    /// <summary>Issun, the application for music, and the only one Issun connects as so far.</summary>
    public static string Listening { get; } = Id("IssunDiscordListening");

    // Issun 2, 3 and 4, for games and whatever else a source sends
    // (CLAUDE.md, Queued work item 6).
    public static string Playing { get; } = Id("IssunDiscordPlaying");
    public static string Watching { get; } = Id("IssunDiscordWatching");
    public static string Competing { get; } = Id("IssunDiscordCompeting");

    private static string Id(string key) => IssunInfo.Metadata(key) ?? "";
}
