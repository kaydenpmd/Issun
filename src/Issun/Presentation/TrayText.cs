using System.Text;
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
    private const string Separator = " · ";

    /// <param name="discordProblem">The Discord InfoBar's words, which stay through a reconnect, or null while it shows nothing.</param>
    public static string Tooltip(HostSnapshot s, DateTime nowLocal, string? discordProblem)
    {
        var discord = s.Discord.State == DiscordLinkState.Connected ? null : StatusText.Discord(s.Discord, discordProblem);
        string state;
        if (s.Track is { } track)
        {
            // The song is cut, never the problem.
            var room = MaxLength - Name.Length - (discord is null ? 0 : 1 + discord.Length);
            state = Song(NowPlayingText.Title(track), NowPlayingText.Artist(track), room);
            if (discord is not null)
                state += "\n" + discord;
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

    /// <summary>The song's line within <paramref name="room"/> characters. The artist is cut first, and then the title.</summary>
    private static string Song(string title, string artist, int room)
    {
        var line = InOwnOrder(title) + Separator + InOwnOrder(artist);
        if (line.Length <= room)
            return line;
        // A name's marks go around what's left of it, so a cut name is still
        // closed, and they count toward the room.
        var forArtist = room - InOwnOrder(title).Length - Separator.Length - MarksAround(artist);
        return forArtist >= 2
            ? InOwnOrder(title) + Separator + InOwnOrder(Cut(artist, forArtist))
            : InOwnOrder(Cut(title, room - MarksAround(title)));
    }

    /// <summary>
    /// A title or an artist that starts right to left, as Hebrew and Arabic
    /// do, between the marks that keep its own reading order inside the
    /// tooltip's left-to-right line: U+202B before it, and U+202C and U+200E
    /// after it. Without them the "!" at a title's end, or a "(feat. ...)"
    /// after it, lands on the wrong side. The newer isolates, U+2068 and
    /// U+2069, aren't used: in tests on Dec 27, 2026, WinUI's text ignored
    /// them and GDI drew them as boxes. Other text comes back as it is.
    /// </summary>
    internal static string InOwnOrder(string text) =>
        StartsRightToLeft(text) ? "\u202B" + text + "\u202C\u200E" : text;

    private static int MarksAround(string text) => StartsRightToLeft(text) ? 3 : 0;

    /// <summary>Whether the first letter is in one of Unicode's ranges for right-to-left scripts, where a letter is R or AL by default.</summary>
    private static bool StartsRightToLeft(string text)
    {
        foreach (var rune in text.EnumerateRunes())
        {
            if (Rune.IsLetter(rune))
            {
                return rune.Value is (>= 0x0590 and <= 0x08FF) or (>= 0xFB1D and <= 0xFDFF) or (>= 0xFE70 and <= 0xFEFF)
                    or (>= 0x10800 and <= 0x10FFF) or (>= 0x1E800 and <= 0x1EFFF);
            }
        }
        return false;
    }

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
