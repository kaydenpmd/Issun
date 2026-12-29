using Issun.Core.Discord;
using Issun.Presentation;

namespace Issun.Core.Tests.Presentation;

public class TrayTextTests
{
    private static readonly TrackInfo Song = new() { Title = "HUMBLE.", Artist = "Kendrick Lamar" };
    private static readonly DiscordStatus Connected = new(DiscordLinkState.Connected, "someone", null);

    private static DiscordStatus Disconnected(string? detail) => new(DiscordLinkState.Disconnected, null, detail);

    /// <summary>The tooltip as the window's view model asks for it, with the words the Discord InfoBar shows.</summary>
    private static string Tooltip(TrackInfo? track, DiscordStatus discord, string? showing = null) =>
        TrayText.Tooltip(
            new HostSnapshot { Track = track, Discord = discord, Server = new ServerStatus(true, 8787, null), LastCheckinAt = 1 },
            new DateTime(2026, 12, 29, 12, 0, 0),
            StatusText.DiscordProblem(discord, showing));

    [Fact]
    public void A_song_that_reaches_Discord_has_two_lines() =>
        Assert.Equal("Issun\nHUMBLE. · Kendrick Lamar", Tooltip(Song, Connected));

    [Fact]
    public void A_song_that_doesnt_reach_Discord_has_the_problem_on_a_third_line() =>
        Assert.Equal("Issun\nHUMBLE. · Kendrick Lamar\nDiscord isn't running", Tooltip(Song, Disconnected(PresenceWorker.NotRunningDetail)));

    [Theory]
    [InlineData(PresenceWorker.NotRunningDetail, "Discord isn't running")]
    [InlineData(PresenceWorker.LostDetail, "Lost the connection to Discord")]
    [InlineData(PresenceWorker.NotRespondingDetail, "Discord isn't responding")]
    [InlineData(PresenceWorker.RefusedDetail, "Discord refused the connection")]
    [InlineData(PresenceWorker.InvalidIdDetail, "Discord doesn't recognize this version of Issun")]
    public void Without_a_song_the_problem_is_alone_in_its_short_form(string detail, string shortForm) =>
        Assert.Equal("Issun\n" + shortForm, Tooltip(null, Disconnected(detail)));

    [Fact]
    public void The_problem_stays_while_Discord_reconnects()
    {
        var reconnecting = new DiscordStatus(DiscordLinkState.Connecting, null, null);

        Assert.Equal("Issun\nHUMBLE. · Kendrick Lamar\nDiscord isn't running", Tooltip(Song, reconnecting, PresenceWorker.NotRunningDetail));
        Assert.Equal("Issun\nDiscord isn't running", Tooltip(null, reconnecting, PresenceWorker.NotRunningDetail));
    }

    [Fact]
    public void A_state_without_a_reason_names_Discord()
    {
        Assert.Equal("Issun\nConnecting to Discord…", Tooltip(null, new DiscordStatus(DiscordLinkState.Connecting, null, null)));
        Assert.Equal("Issun\nNot connected to Discord", Tooltip(null, Disconnected(null)));
        Assert.Equal("Issun\nNot playing", Tooltip(null, Connected));
    }

    [Fact]
    public void A_long_song_is_cut_and_the_problem_never_is()
    {
        var tip = Tooltip(Song with { Title = new string('a', 200) }, Disconnected(PresenceWorker.InvalidIdDetail));

        Assert.Equal(TrayText.MaxLength, tip.Length);
        Assert.EndsWith("a…\nDiscord doesn't recognize this version of Issun", tip);
    }

    [Fact]
    public void The_cut_never_splits_an_emoji()
    {
        // 72 characters of the song fit beside this problem, and the 72nd would be the emoji's first half.
        var tip = Tooltip(Song with { Title = new string('a', 71) + "\uD83D\uDE00\uD83D\uDE00" }, Disconnected(PresenceWorker.InvalidIdDetail));

        Assert.DoesNotContain(tip, char.IsSurrogate);
        Assert.Equal("Issun\n" + new string('a', 71) + "…\nDiscord doesn't recognize this version of Issun", tip);
    }
}
