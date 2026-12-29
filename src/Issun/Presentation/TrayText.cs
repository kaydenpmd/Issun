using Issun.Core;

namespace Issun.Presentation;

/// <summary>
/// The tray icon's tooltip: Issun, then the track when there is one, otherwise
/// the thing most worth knowing. While a track plays and Discord isn't
/// connected, a third line says so, because with the window closed the
/// tooltip is the only place that says why nobody sees the song on Discord.
/// </summary>
public static class TrayText
{
    /// <summary>
    /// NotifyIcon refuses text longer than 127 characters with an exception
    /// (the shell's own buffer is 128 including the terminator), and a long
    /// title plus artist gets there easily.
    /// </summary>
    public const int MaxLength = 127;

    private const string Name = "Issun\n";

    /// <param name="discordProblem">The Discord InfoBar's words, which stay through a reconnect, or null while it shows nothing.</param>
    public static string Tooltip(HostSnapshot s, DateTime nowLocal, string? discordProblem)
    {
        var discord = s.Discord.State == DiscordLinkState.Connected ? null : StatusText.Discord(s.Discord, discordProblem);
        string state;
        if (s.Track is { } track)
        {
            state = $"{NowPlayingText.Title(track)} · {NowPlayingText.Artist(track)}";
            // The song is cut, never the problem.
            if (discord is not null)
                state = Cut(state, MaxLength - Name.Length - 1 - discord.Length) + "\n" + discord;
        }
        else if (!s.Server.Listening)
            state = "Not receiving: " + StatusText.Receiver(s.Server);
        else if (s.LastCheckinAt <= 0)
            state = "Waiting for the first push";
        else if (s.PhoneSilent)
            state = $"Source quiet since {TimeText.Moment(s.LastCheckinAt, nowLocal)}";
        else
            state = discord ?? "Not playing";
        return Clip(Name + state);
    }

    public static string Clip(string text) => Cut(text, MaxLength);

    /// <summary>The text, or as much of its start as fits in <paramref name="max"/> characters with "…" at the end.</summary>
    private static string Cut(string text, int max)
    {
        if (text.Length <= max)
            return text;
        var cut = Math.Max(max, 1) - 1;
        // Never split an emoji (a surrogate pair) in half, because the shell would draw
        // the orphaned half as a box.
        if (cut > 0 && char.IsHighSurrogate(text[cut - 1]))
            cut--;
        return text[..cut].TrimEnd() + "…";
    }
}
