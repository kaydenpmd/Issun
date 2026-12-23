using Issun.Core.Host;
using Issun.Core.Platform;
using Issun.Core.Presence;
using Issun.Core.State;
using Issun.Core.Tests.Platform;
using System.Text.Json.Nodes;

namespace Issun.Core.Tests.Host;

/// <summary>The host and the log it shares, with a stand-in for logs.kaydenpmd.net.</summary>
[Collection(InTurn)]
public sealed class SharedLogTests : IDisposable
{
    /// <summary>
    /// The collection of the classes that set something of the whole process's,
    /// so xunit runs them in turn. The log has one outbox, which LogOutboxTests
    /// sets too, and one of SelfInstallTests sets ISSUN_HOME, as a test here does.
    /// </summary>
#if WINDOWS
    internal const string InTurn = AutostartTests.TestsRoot;
#else
    internal const string InTurn = "the shared log";
#endif

    // With a key in its settings the host doesn't look for a free port, 8787 first.
    private const string Unanswered = """{ "key": "a key" }""";
    private const string Answered = """{ "key": "a key", "shareLogAs": "1a2b3c4d5e6f7081" }""";

    private readonly TempFolder _folder = new();
    private readonly ManualClock _clock = new();

    public void Dispose()
    {
        // The log is one for the whole process, so no test leaves an outbox in it.
        Log.UseOutbox(null, soFar: false);
        _folder.Dispose();
    }

    private string SettingsFile => _folder.File("settings.json");

    /// <summary>The app's host as it is on a system, with its files in this test's folder. Nothing here starts it.</summary>
    private IssunHost HostOn(string system, StandInReceiver receiver, string settings)
    {
        File.WriteAllText(SettingsFile, settings);
        return Here(() => new IssunHost(_clock, LogOutbox.AddressFor(system), receiver));
    }

    private IssunHost Here(Func<IssunHost> make)
    {
        var before = Environment.GetEnvironmentVariable("ISSUN_HOME");
        try
        {
            Environment.SetEnvironmentVariable("ISSUN_HOME", _folder.Path);
            return make();
        }
        finally
        {
            Environment.SetEnvironmentVariable("ISSUN_HOME", before);
        }
    }

    [Theory]
    [InlineData("Windows", "https://logs.kaydenpmd.net/issun/windows")]
    [InlineData("macOS", "https://logs.kaydenpmd.net/issun/mac")]
    [InlineData("Linux", null)]
    public void Every_system_but_linux_has_an_address_for_its_logs(string system, string? address) =>
        Assert.Equal(address, LogOutbox.AddressFor(system));

    [Theory]
    [InlineData("Windows", false, true)]
    [InlineData("Windows", true, true)]
    [InlineData("macOS", false, true)]
    [InlineData("macOS", true, true)]
    [InlineData("Linux", false, false)]
    // The settings file of a Windows PC that shares its log.
    [InlineData("Linux", true, false)]
    public async Task A_yes_sends_the_log_everywhere_but_on_linux(string system, bool already, bool sends)
    {
        var receiver = new StandInReceiver(LogOutbox.AddressFor(system) ?? "nowhere");
        var host = HostOn(system, receiver, already ? Answered : Unanswered);
        // The log is one for the whole process, so other tests' lines are in it too.
        var mark = Guid.NewGuid().ToString("N");
        Log.Write($"one {mark:public}");
        using var stop = new CancellationTokenSource();
        var sending = host.ShareLogAsync(stop.Token);
        if (!already || !sends)
            await host.UpdateSettingsAsync(host.Settings.WithLogShared(true));

        if (sends)
        {
            Assert.True(host.Settings.SharesLog());
            Assert.True(await receiver.Came.WaitAsync(TimeSpan.FromSeconds(10)));
            Assert.EndsWith($"  one {mark}", Assert.Single(receiver.Log, l => l.Contains(mark, StringComparison.Ordinal)), StringComparison.Ordinal);
            await stop.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => sending);
            return;
        }

        Assert.Null(host.Settings.SharesLog());
        Assert.Null(new SettingsStore(SettingsFile).Current.ShareLogAs);
        Assert.True(sending.IsCompletedSuccessfully);
        Log.Flush();
        Assert.Empty(receiver.Log);
        Assert.Empty(Directory.GetFiles(_folder.Path, "shared.log*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task The_app_itself_has_an_outbox_everywhere_but_on_linux()
    {
        File.WriteAllText(SettingsFile, Answered);
        var host = Here(() => new IssunHost(_clock));

        Assert.Equal(OperatingSystem.IsLinux() ? null : true, host.Settings.SharesLog());
        // With an outbox this would send, and NothingLeaves would end the run.
        if (OperatingSystem.IsLinux())
            await host.ShareLogAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public void The_same_answer_again_keeps_this_copys_number()
    {
        var yes = new Settings().WithLogShared(true);
        Assert.Matches("^[0-9a-f]{16}$", yes.ShareLogAs);
        Assert.Equal(yes.ShareLogAs, yes.WithLogShared(true).ShareLogAs);

        var no = yes.WithLogShared(false);
        Assert.False(no.WithLogShared(false).SharesLog());
        Assert.NotEqual(yes.ShareLogAs, no.WithLogShared(true).ShareLogAs);
    }

    /// <summary>
    /// Each value gets into Issun's own log through the code that handles it,
    /// and none of them into the log that goes out.
    /// </summary>
    [Fact]
    public async Task What_is_private_stays_on_this_computer()
    {
        const string song = "A Title of Mine", artist = "An Artist of Mine", album = "An Album of Mine", storeId = "1781270323";
        const string phone = "Somebody’s iPhone", headset = "Somebody’s AirPods", discordId = "100000000000000001";
        const string tailnet = "mypc.example-tailnet.ts.net", ip = "100.101.102.103";
        var person = Path.Combine("Users", "somebody");
        var receiver = new StandInReceiver(LogOutbox.AddressFor("Windows")!);
        var host = HostOn("Windows", receiver, Answered);
        var config = new MutableConfig(new Settings());
        using var here = Log.Capture();

        // A song without a cover, on its way to Discord.
        new ActivityBuilder(config).Build(
            new TrackInfo { Title = song, Artist = artist, Album = album, StoreId = storeId }, _clock.Now, ArtworkResult.None, null);

        // Two check-ins of a phone, whose headset and whose error name somebody.
        var diag = new PhoneDiagnostics();
        var checkins = new CheckinProcessor(new PhoneState(), diag, new UptimeLog(_folder.File("uptime.log"), diag, _clock, _clock.Now), _clock);
        foreach (var report in new[]
        {
            """{"running":true,"app_uptime_s":10,"route":"Speaker"}""",
            $$"""{"running":true,"app_uptime_s":20,"route":"{{headset}}","last_error":"no sound on {{phone}}, user {{discordId}}"}""",
        })
            checkins.Accept(NowPlayingPush.Parse(JsonNode.Parse($$"""{"playing":false,"diag":{{report}}}""")!.AsObject()));

        // A settings file that can't be read, in somebody's folder.
        Directory.CreateDirectory(_folder.File(person));
        File.WriteAllText(_folder.File(Path.Combine(person, "settings.json")), "not settings");
        _ = new SettingsStore(_folder.File(Path.Combine(person, "settings.json")), _ => true);

        // Tailscale, which names this PC and another device.
        var runner = new FakeRunner()
            .Answer("status --json", TailscaleFixtures.StatusRunning)
            .Answer("funnel status --json", new ProcessResult(true, 1, "", $"dial tcp {ip}:443 from {tailnet}: connection refused", false));
        await new TailscaleCli(runner, () => "tailscale").ProbeAsync(8787, CancellationToken.None);

        using var stop = new CancellationTokenSource();
        var sending = host.ShareLogAsync(stop.Token);
        Assert.True(await receiver.Came.WaitAsync(TimeSpan.FromSeconds(10)));
        await stop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => sending);

        var full = string.Join('\n', here.Lines);
        var sent = string.Join('\n', receiver.Log);
        // The lines themselves went, without the values.
        Assert.Contains("[art] UNRESOLVED <private> — <private> [<private>] store_id=<private> uploaded_jpeg=no", sent, StringComparison.Ordinal);
        Assert.Contains("[keepalive] resume failed: <private>", sent, StringComparison.Ordinal);
        Assert.Contains("[tailscale] funnel status --json exited 1: <private>", sent, StringComparison.Ordinal);
        foreach (var value in new[] { song, artist, album, storeId, phone, headset, discordId, ip, person, _folder.Path })
        {
            Assert.Contains(value, full, StringComparison.Ordinal);
            Assert.DoesNotContain(value, sent, StringComparison.Ordinal);
        }
        // Issun's own log leaves the tailnet's name out too.
        Assert.DoesNotContain(tailnet, sent, StringComparison.Ordinal);
    }

#if WINDOWS
    [Fact]
    public async Task A_yes_counts_only_once_what_a_no_left_is_deleted()
    {
        var mark = Guid.NewGuid().ToString("N");
        var kept = _folder.File("shared.log");
        IssunHost host;
        using (var held = new StreamWriter(new FileStream(kept, FileMode.Create, FileAccess.Write, FileShare.None)))
        {
            held.WriteLine($"left {mark}");
            host = HostOn("Windows", new StandInReceiver("nowhere"), Unanswered);
            await Assert.ThrowsAsync<IOException>(() => host.UpdateSettingsAsync(host.Settings.WithLogShared(true)));
        }
        Assert.Null(new SettingsStore(SettingsFile).Current.SharesLog());

        Log.Write($"before {mark:public}");
        await host.UpdateSettingsAsync(host.Settings.WithLogShared(true));
        Log.Flush();

        using var reader = new StreamReader(new FileStream(kept, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
        var lines = (await reader.ReadToEndAsync()).Split(Environment.NewLine);
        Assert.EndsWith($"  before {mark}", Assert.Single(lines, l => l.Contains(mark, StringComparison.Ordinal)), StringComparison.Ordinal);
    }
#endif
}
