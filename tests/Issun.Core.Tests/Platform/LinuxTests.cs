#if !WINDOWS
using Issun.Core.Platform;
using Issun.Core.Receiver;

namespace Issun.Core.Tests.Platform;

/// <summary>Where the Linux app keeps its files, its Flatpak's sandbox watch, and its curled quotes.</summary>
public class LinuxTests
{
    [Fact]
    public void Folders_follow_the_xdg_variables_and_fall_back_to_the_specifications_defaults()
    {
        var environment = new Dictionary<string, string>
        {
            ["XDG_CONFIG_HOME"] = "/home/someone/.var/app/io.github.kaydenpmd.Issun/config",
            ["XDG_STATE_HOME"] = "relative/state",
        };
        string? Get(string name) => environment.GetValueOrDefault(name);

        Assert.Equal("/home/someone/.var/app/io.github.kaydenpmd.Issun/config/issun", Paths.XdgFolder(Get, "/home/someone", "XDG_CONFIG_HOME", ".config"));
        Assert.Equal("/home/someone/.local/share/issun", Paths.XdgFolder(Get, "/home/someone", "XDG_DATA_HOME", ".local/share"));
        // A relative path counts as unset, as the specification asks.
        Assert.Equal("/home/someone/.local/state/issun", Paths.XdgFolder(Get, "/home/someone", "XDG_STATE_HOME", ".local/state"));
    }

    [Fact]
    public void The_probes_answer_reads_back()
    {
        var view = new SandboxView(["/run/user/1000/discord-ipc-0"], true);

        var read = FlatpakSandbox.Parse(FlatpakSandbox.Describe(view));

        Assert.NotNull(read);
        Assert.Equal(view.Discord, read.Discord);
        Assert.True(read.Tailscale);
        Assert.Null(FlatpakSandbox.Parse("flatpak-spawn: something else"));
    }

    [Fact]
    public void Only_what_this_sandbox_needs_and_a_new_one_reaches_is_a_reason_to_start_again()
    {
        var fresh = new SandboxView(["/run/user/1000/discord-ipc-0"], true);

        var reason = FlatpakSandbox.WhatsNew(needDiscord: true, needTailscale: true, fresh)!;
        Assert.Equal("a new sandbox reaches Discord at /run/user/1000/discord-ipc-0 and tailscaled, which this one can't", reason.Full);
        Assert.Equal("a new sandbox reaches Discord at <private> and tailscaled, which this one can't", reason.Shared);
        Assert.Null(FlatpakSandbox.WhatsNew(needDiscord: false, needTailscale: false, fresh));
        Assert.Null(FlatpakSandbox.WhatsNew(needDiscord: true, needTailscale: true, new SandboxView([], false)));
    }

    [Fact]
    public async Task The_watch_asks_a_new_sandbox_only_while_something_is_out_of_reach()
    {
        var connected = true;
        var asked = 0;
        var watch = new SandboxWatch(
            discordConnected: () => connected,
            tailscaleRunning: () => true,
            lookHere: (_, _, _) => Task.FromResult(new SandboxView([], true)),
            lookFresh: _ =>
            {
                asked++;
                return Task.FromResult<(SandboxView?, LogText?)>((new SandboxView(["/run/user/1000/discord-ipc-0"], true), null));
            },
            interval: TimeSpan.FromMilliseconds(20));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));

        var running = watch.RunAsync(timeout.Token);
        await Task.Delay(100);
        Assert.Equal(0, asked);
        connected = false;

        Assert.Equal("a new sandbox reaches Discord at /run/user/1000/discord-ipc-0, which this one can't", (await running)!.Full);
        Assert.Equal(1, asked);
    }

    [Fact]
    public async Task A_new_sandbox_that_reaches_nothing_more_changes_nothing_and_the_watch_stops_when_asked()
    {
        var watch = new SandboxWatch(
            discordConnected: () => false,
            tailscaleRunning: () => true,
            lookHere: (_, _, _) => Task.FromResult(new SandboxView([], true)),
            lookFresh: _ => Task.FromResult<(SandboxView?, LogText?)>((null, $"flatpak-spawn exited 1")),
            interval: TimeSpan.FromMilliseconds(20));
        using var log = Log.Capture();
        using var stop = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));

        Assert.Null(await watch.RunAsync(stop.Token));
        Assert.Single(log.Lines, l => l == "[sandbox] couldn't look from a new sandbox: flatpak-spawn exited 1");
    }

    [Theory]
    [InlineData("Discord isn't running.", "Discord isn’t running.")]
    [InlineData("It reports \"NoState\". Run it.", "It reports “NoState”. Run it.")]
    [InlineData("'quoted' (\"too\")", "‘quoted’ (“too”)")]
    public void Straight_quotes_curl(string straight, string curled) => Assert.Equal(curled, ReceiverEvents.Curl(straight));
}
#endif
