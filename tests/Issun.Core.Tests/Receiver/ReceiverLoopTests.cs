using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using Issun.Core.Receiver;
using Issun.Core.Tests.Platform;

namespace Issun.Core.Tests.Receiver;

public class ReceiverLoopTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task It_says_hello_then_the_settings_then_what_the_host_shows()
    {
        var host = new FakeHost { FirstRun = true };
        await using var app = new FakeApp(host);

        var hello = await app.NextAsync("hello");
        Assert.Equal(IssunInfo.Version, hello.GetProperty("version").GetString());
        Assert.Equal(Environment.ProcessId, hello.GetProperty("process").GetInt32());
        Assert.True(hello.GetProperty("firstRun").GetBoolean());
        // Not compared with Paths.SettingsFile, which a test that sets ISSUN_HOME can move while this runs.
        Assert.EndsWith("settings.json", hello.GetProperty("settingsFile").GetString());

        var settings = await app.NextAsync("settings");
        Assert.Equal(host.Settings.Key, settings.GetProperty("key").GetString());
        Assert.Equal(8787, settings.GetProperty("port").GetInt32());

        await app.NextAsync("snapshot");
        Assert.Equal(new[] { "hello", "settings", "snapshot" }, app.Seen);
    }

    [Fact]
    public async Task A_snapshot_has_the_words_discord_is_sent_and_every_status()
    {
        var host = new FakeHost();
        host.Snapshot = new HostSnapshot
        {
            Track = new TrackInfo { Artist = "Kendrick Lamar", Album = "i - Single" },
            Explicit = true,
            LastCheckinAt = 1_800_000_000.5,
            PhoneVersion = "1.0 (296)",
            SourceName = "Ammy",
            Sources = ["Ammy on iPhone", "Ammy on iPad"],
            Discord = new DiscordStatus(DiscordLinkState.Connected, "demo-user", null),
            Server = new ServerStatus(true, 8787, null),
            Tailscale = new TailscaleStatus(true, true, "issun-mac.example-tailnet.ts.net", true, true, null),
            PublicBase = "https://issun-mac.example-tailnet.ts.net",
        };
        await using var app = new FakeApp(host);

        var s = await app.NextAsync("snapshot");
        var track = s.GetProperty("track");
        Assert.Equal("Unknown Track", track.GetProperty("title").GetString());
        Assert.Equal("Kendrick Lamar", track.GetProperty("artist").GetString());
        Assert.True(s.GetProperty("explicit").GetBoolean());
        Assert.Equal(1_800_000_000.5, s.GetProperty("lastCheckinAt").GetDouble());
        Assert.Equal("Ammy", s.GetProperty("sourceName").GetString());
        Assert.Equal(["Ammy on iPhone", "Ammy on iPad"], s.GetProperty("sources").EnumerateArray().Select(source => source.GetString()));
        Assert.Equal("connected", s.GetProperty("discord").GetProperty("state").GetString());
        Assert.True(s.GetProperty("server").GetProperty("listening").GetBoolean());
        Assert.False(s.GetProperty("server").GetProperty("portUnavailable").GetBoolean());
        Assert.True(s.GetProperty("tailscale").GetProperty("funnelTargetsPort").GetBoolean());
        Assert.Equal("https://issun-mac.example-tailnet.ts.net/now-playing", s.GetProperty("endpointUrl").GetString());
    }

    [Fact]
    public async Task Nothing_playing_and_tailscale_not_yet_checked_are_null()
    {
        await using var app = new FakeApp(new FakeHost());

        var s = await app.NextAsync("snapshot");
        Assert.Equal(JsonValueKind.Null, s.GetProperty("track").ValueKind);
        Assert.Equal(JsonValueKind.Null, s.GetProperty("tailscale").ValueKind);
        Assert.Equal(JsonValueKind.Null, s.GetProperty("endpointUrl").ValueKind);
    }

    [Fact]
    public async Task A_change_in_the_host_sends_a_new_snapshot()
    {
        var host = new FakeHost();
        await using var app = new FakeApp(host);
        await app.NextAsync("snapshot");

        host.Snapshot = host.Snapshot with { PhoneSilent = true };
        host.RaiseChanged();

        var s = await app.NextAsync("snapshot");
        Assert.True(s.GetProperty("phoneSilent").GetBoolean());
    }

    [Fact]
    public async Task A_snapshot_that_changes_with_the_clock_is_sent_without_a_signal()
    {
        var host = new FakeHost();
        await using var app = new FakeApp(host);
        await app.NextAsync("snapshot");

        host.Snapshot = host.Snapshot with { PhoneSilent = true };

        var s = await app.NextAsync("snapshot");
        Assert.True(s.GetProperty("phoneSilent").GetBoolean());
    }

    [Fact]
    public async Task A_snapshot_that_hasnt_changed_isnt_sent_again()
    {
        var host = new FakeHost();
        await using var app = new FakeApp(host);
        await app.NextAsync("snapshot");

        host.RaiseChanged();
        await Task.Delay(TimeSpan.FromSeconds(1.5));
        app.Send("""{"op":"uptimeSummary","id":11}""");
        await app.ReplyAsync(11);

        Assert.Single(app.Seen, e => e == "snapshot");
    }

    [Fact]
    public async Task The_apps_log_lines_go_into_the_log()
    {
        using var log = Log.Capture();
        var host = new FakeHost();
        await using var app = new FakeApp(host);

        app.Send("""{"op":"log","line":"[ui] menu: Settings…"}""");
        await app.CloseAsync();

        Assert.Contains("[ui] menu: Settings…", log.Lines);
    }

    [Fact]
    public async Task A_line_that_isnt_a_command_is_logged_without_its_text_and_the_next_one_still_runs()
    {
        using var log = Log.Capture();
        var host = new FakeHost();
        await using var app = new FakeApp(host);

        app.Send("""{"key":"a-secret-value""");
        app.Send("""{"op":"uptimeSummary","id":4}""");

        var reply = await app.ReplyAsync(4);
        Assert.True(reply.GetProperty("ok").GetBoolean());
        Assert.Contains(log.Lines, l => l.StartsWith("[receiver] couldn't read a line from the app: ", StringComparison.Ordinal));
        Assert.DoesNotContain(log.Lines, l => l.Contains("a-secret-value", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_setting_changes_then_the_app_hears_it_before_the_reply()
    {
        var host = new FakeHost();
        await using var app = new FakeApp(host);
        await app.NextAsync("settings");

        // A port in the command changes nothing: only the settings file changes it.
        app.Send("""{"op":"settings","id":1,"port":9000,"shareLog":true}""");

        var settings = await app.NextAsync("settings");
        Assert.Equal(8787, settings.GetProperty("port").GetInt32());
        Assert.True(settings.GetProperty("shareLog").GetBoolean());
        Assert.True((await app.ReplyAsync(1)).GetProperty("ok").GetBoolean());
        Assert.Equal(8787, host.Settings.Port);
        Assert.True(host.Settings.SharesLog());
    }

    [Fact]
    public async Task The_answer_about_the_log_reaches_the_host_and_comes_back_in_the_settings()
    {
        var host = new FakeHost();
        await using var app = new FakeApp(host);
        Assert.Equal(JsonValueKind.Null, (await app.NextAsync("settings")).GetProperty("shareLog").ValueKind);

        app.Send("""{"op":"settings","id":1,"shareLog":true}""");
        Assert.True((await app.NextAsync("settings")).GetProperty("shareLog").GetBoolean());
        Assert.Matches("^[0-9a-f]{16}$", host.Settings.ShareLogAs);

        app.Send("""{"op":"settings","id":2,"shareLog":false}""");
        Assert.False((await app.NextAsync("settings")).GetProperty("shareLog").GetBoolean());
        Assert.Equal("", host.Settings.ShareLogAs);

        // A command without an answer leaves the one there is.
        app.Send("""{"op":"settings","id":3}""");
        Assert.False((await app.NextAsync("settings")).GetProperty("shareLog").GetBoolean());
    }

    [Fact]
    public async Task The_apps_line_is_private_as_a_whole_unless_it_brings_its_shared_text()
    {
        await using var app = new FakeApp(new FakeHost());
        var mark = Guid.NewGuid().ToString("N");
        app.Send($$"""{"op":"log","line":"[ui] {{mark}} one"}""");
        app.Send($$"""{"op":"log","line":"[ui] {{mark}} two","shared":"[ui] <private> two"}""");
        app.Send("""{"op":"settings","id":1}""");
        await app.ReplyAsync(1);

        Assert.Equal(["<private>", "[ui] <private> two"], Log.Recent().Where(e => e.Text.Contains(mark, StringComparison.Ordinal)).Select(e => e.Shared));
    }

    [Fact]
    public async Task A_port_another_program_has_reaches_the_app_with_its_flag()
    {
        var host = new FakeHost();
        host.Snapshot = new HostSnapshot { Server = new ServerStatus(false, 8787, "Another program is using port 8787.", PortUnavailable: true) };
        await using var app = new FakeApp(host);

        var server = (await app.NextAsync("snapshot")).GetProperty("server");
        Assert.False(server.GetProperty("listening").GetBoolean());
        Assert.Equal("Another program is using port 8787.", server.GetProperty("error").GetString());
        Assert.True(server.GetProperty("portUnavailable").GetBoolean());
    }

    [Fact]
    public async Task A_setting_the_host_refuses_is_answered_with_its_reason()
    {
        var host = new FakeHost();
        await using var app = new FakeApp(host);

        host.Refusal = "Couldn't save the settings.";
        app.Send("""{"op":"settings","id":2,"shareLog":true}""");

        var reply = await app.ReplyAsync(2);
        Assert.False(reply.GetProperty("ok").GetBoolean());
        // On Linux the receiver curls the apostrophe, as GNOME's and KDE's rules ask.
        Assert.Equal(ReceiverEvents.Prose("Couldn't save the settings."), reply.GetProperty("error").GetString());
        Assert.Null(host.Settings.SharesLog());
    }

    [Fact]
    public async Task A_new_key_reaches_the_app_in_a_settings_event()
    {
        var host = new FakeHost();
        await using var app = new FakeApp(host);
        await app.NextAsync("settings");

        app.Send("""{"op":"newKey","id":3}""");

        var settings = await app.NextAsync("settings");
        Assert.Equal("second-key", settings.GetProperty("key").GetString());
        Assert.True((await app.ReplyAsync(3)).GetProperty("ok").GetBoolean());
    }

    [Fact]
    public async Task Turning_on_funnel_answers_with_tailscales_output()
    {
        var host = new FakeHost { FunnelResult = (false, "Funnel is not enabled on your tailnet.") };
        await using var app = new FakeApp(host);

        app.Send("""{"op":"enableFunnel","id":5}""");

        var reply = await app.ReplyAsync(5);
        Assert.False(reply.GetProperty("ok").GetBoolean());
        Assert.Equal("Funnel is not enabled on your tailnet.", reply.GetProperty("output").GetString());
    }

    [Fact]
    public async Task Refresh_and_uptime_answer_when_done()
    {
        var host = new FakeHost();
        await using var app = new FakeApp(host);

        app.Send("""{"op":"refreshTailscale","id":6}""");
        app.Send("""{"op":"uptimeSummary","id":7}""");

        Assert.True((await app.ReplyAsync(6)).GetProperty("ok").GetBoolean());
        Assert.Equal(1, host.Refreshes);
        Assert.Equal("up 3 days", (await app.ReplyAsync(7)).GetProperty("text").GetString());
    }

    [Fact]
    public async Task An_unknown_command_is_answered_and_logged()
    {
        using var log = Log.Capture();
        await using var app = new FakeApp(new FakeHost());

        app.Send("""{"op":"dance","id":8}""");

        var reply = await app.ReplyAsync(8);
        Assert.False(reply.GetProperty("ok").GetBoolean());
        Assert.Equal("unknown command dance", reply.GetProperty("error").GetString());
        Assert.Contains("[receiver] the app sent a command the receiver doesn't know: dance", log.Lines);
    }

    [Fact]
    public async Task Commands_wait_for_the_host_to_start()
    {
        var starting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var host = new FakeHost { Starting = starting.Task };
        await using var app = new FakeApp(host);

        app.Send("""{"op":"refreshTailscale","id":9}""");
        await Task.Delay(200);
        Assert.Equal(0, host.Refreshes);

        starting.SetResult();
        Assert.True((await app.ReplyAsync(9)).GetProperty("ok").GetBoolean());
        Assert.Equal(1, host.Refreshes);
    }

    [Fact]
    public async Task A_host_that_fails_to_start_is_logged_and_commands_still_run()
    {
        using var log = Log.Capture();
        var host = new FakeHost { Starting = Task.FromException(new InvalidOperationException("no port")) };
        await using var app = new FakeApp(host);

        app.Send("""{"op":"refreshTailscale","id":10}""");

        Assert.True((await app.ReplyAsync(10)).GetProperty("ok").GetBoolean());
        Assert.Contains("[receiver] the host didn't start: InvalidOperationException: no port", log.Lines);
    }

    [Fact]
    public async Task Quit_ends_the_loop_with_the_input_still_open()
    {
        await using var app = new FakeApp(new FakeHost());

        app.Send("""{"op":"quit"}""");

        await app.Run.WaitAsync(Patience);
    }

    [Fact]
    public async Task Closing_the_input_ends_the_loop()
    {
        using var log = Log.Capture();
        await using var app = new FakeApp(new FakeHost());

        await app.CloseAsync();

        Assert.Contains("[receiver] the app closed its end of the input", log.Lines);
    }

    [Fact]
    public async Task An_app_that_stops_reading_is_logged_once()
    {
        using var log = Log.Capture();
        var host = new FakeHost();
        var input = Channel.CreateUnbounded<string>();
        var run = new ReceiverLoop(host, new LineReader(input.Reader), new BrokenStream()).RunAsync();

        host.RaiseChanged();
        host.RaiseChanged();
        input.Writer.Complete();
        await run.WaitAsync(Patience);

        Assert.Single(log.Lines, l => l.StartsWith("[receiver] couldn't write to the app: ", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("[]", "a command is a JSON object")]
    [InlineData("""{"id":1}""", "a command has an \"op\"")]
    [InlineData("""{"op":7}""", "a command has an \"op\"")]
    public void A_line_without_an_op_is_not_a_command(string line, string why)
    {
        var ex = Assert.Throws<JsonException>(() => ReceiverCommand.Parse(line));
        Assert.Equal(why, ex.Message);
    }

    [Fact]
    public void Fields_of_the_wrong_kind_are_left_out()
    {
        var command = ReceiverCommand.Parse("""{"op":"settings","id":"1","shareLog":"yes","line":3}""");

        Assert.Equal(new ReceiverCommand("settings", null, null, null, null), command);
    }

    [Fact]
    public void Numbers_that_dont_fit_are_left_out()
    {
        Assert.Equal(new ReceiverCommand("settings", null, null, null, null),
            ReceiverCommand.Parse("""{"op":"settings","id":1.5}"""));
        Assert.Equal(new ReceiverCommand("settings", 2, null, null, false),
            ReceiverCommand.Parse("""{"op":"settings","id":2,"shareLog":false}"""));
    }

    /// <summary>The app's side: what it sends the receiver and what it hears back.</summary>
    private sealed class FakeApp : IAsyncDisposable
    {
        private readonly Channel<string> _toReceiver = Channel.CreateUnbounded<string>();
        private readonly LineCollector _fromReceiver = new();

        public FakeApp(IIssunHost host) =>
            Run = new ReceiverLoop(host, new LineReader(_toReceiver.Reader), _fromReceiver).RunAsync();

        public Task Run { get; }

        public List<string> Seen { get; } = [];

        public void Send(string line) => _toReceiver.Writer.TryWrite(line);

        public async Task CloseAsync()
        {
            _toReceiver.Writer.TryComplete();
            await Run.WaitAsync(Patience);
        }

        /// <summary>The next event with this name, passing over others.</summary>
        public async Task<JsonElement> NextAsync(string name)
        {
            using var timeout = new CancellationTokenSource(Patience);
            while (true)
            {
                var line = await _fromReceiver.Lines.Reader.ReadAsync(timeout.Token);
                var e = JsonDocument.Parse(line).RootElement;
                var kind = e.GetProperty("event").GetString()!;
                Seen.Add(kind);
                if (kind == name)
                    return e;
            }
        }

        private readonly Dictionary<long, JsonElement> _replies = new();

        /// <summary>
        /// The reply to command ID. The receiver runs each command beside the others,
        /// so replies can come in any order, and one passed over is kept for a
        /// later call. Passed over and dropped, the reply to 7 that came before
        /// the reply to 6 left Refresh_and_uptime_answer_when_done waiting for
        /// it on Windows in CI run 51256621552.
        /// </summary>
        public async Task<JsonElement> ReplyAsync(long id)
        {
            JsonElement reply;
            while (!_replies.Remove(id, out reply))
            {
                var next = await NextAsync("reply");
                _replies[next.GetProperty("id").GetInt64()] = next;
            }
            return reply;
        }

        public async ValueTask DisposeAsync()
        {
            _toReceiver.Writer.TryComplete();
            await Run.WaitAsync(Patience);
        }
    }

    private sealed class LineReader(ChannelReader<string> lines) : TextReader
    {
        public override async ValueTask<string?> ReadLineAsync(CancellationToken ct) =>
            await lines.WaitToReadAsync(ct) && lines.TryRead(out var line) ? line : null;
    }

    /// <summary>Standard output as the app reads it, a line at a time.</summary>
    private sealed class LineCollector : Stream
    {
        private readonly StringBuilder _partial = new();

        public Channel<string> Lines { get; } = Channel.CreateUnbounded<string>();

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            foreach (var c in Encoding.UTF8.GetString(buffer))
            {
                if (c != '\n')
                {
                    _partial.Append(c);
                    continue;
                }
                Lines.Writer.TryWrite(_partial.ToString());
                _partial.Clear();
            }
        }

        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));
        public override void Flush() { }
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }

    /// <summary>A pipe whose reader has gone.</summary>
    private sealed class BrokenStream : Stream
    {
        public override void Write(byte[] buffer, int offset, int count) => throw new IOException("Broken pipe");
        public override void Write(ReadOnlySpan<byte> buffer) => throw new IOException("Broken pipe");
        public override void Flush() { }
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }

    private sealed class FakeHost : IIssunHost
    {
        public event Action? Changed;

        public HostSnapshot Snapshot { get; set; } = new();

        public Settings Settings { get; private set; } = new() { Key = "first-key" };

        public bool FirstRun { get; init; }

        public Task Starting { get; init; } = Task.CompletedTask;

        public (bool Ok, string Output) FunnelResult { get; init; } = (true, "");

        public int Refreshes { get; private set; }

        public string DataFolder => Path.GetTempPath();

#if WINDOWS
        public bool StartWithWindows { get; set; }
#endif

        public void RaiseChanged() => Changed?.Invoke();

        public Task StartAsync(CancellationToken ct = default) => Starting;

        /// <summary>When set, UpdateSettingsAsync refuses with it, as the host refuses a setting it can't use.</summary>
        public string? Refusal { get; set; }

        public Task UpdateSettingsAsync(Settings updated)
        {
            if (Refusal is not null)
                throw new ArgumentException(Refusal);
            Settings = updated;
            return Task.CompletedTask;
        }

        public Task<string> RegenerateKeyAsync()
        {
            Settings = Settings with { Key = "second-key" };
            return Task.FromResult(Settings.Key);
        }

        public Task RefreshTailscaleAsync()
        {
            Refreshes++;
            return Task.CompletedTask;
        }

        public Task<(bool Ok, string Output)> EnableFunnelAsync() => Task.FromResult(FunnelResult);

        public Task<(bool Ok, string Output)> EnableUnattendedAsync() => throw new NotSupportedException();

        public Task<TailscaleInstallResult> InstallTailscaleAsync() => throw new NotSupportedException();

        public string UptimeSummary() => "up 3 days";

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}

public class ReceiverLockTests : IDisposable
{
    private readonly TempFolder _dir = new();

    public void Dispose() => _dir.Dispose();

    [Fact]
    public void A_second_receiver_cant_take_the_lock_until_the_first_lets_go()
    {
        var path = _dir.File("receiver.lock");

        using (var first = ReceiverLock.TryTake(path))
        {
            Assert.NotNull(first);
            Assert.Null(ReceiverLock.TryTake(path));
        }

        using var again = ReceiverLock.TryTake(path);
        Assert.NotNull(again);
    }

    [Fact]
    public void The_locks_folder_is_made_when_missing()
    {
        using var taken = ReceiverLock.TryTake(Path.Combine(_dir.Path, "new folder", "receiver.lock"));

        Assert.NotNull(taken);
    }
}
