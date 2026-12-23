using System.Net;
using Issun.Core.Host;
using Issun.Core.Platform;
using Issun.Core.Tests.Host;
using Issun.Core.Tests.Platform;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;

namespace Issun.Core.Tests;

[Collection(SharedLogTests.InTurn)]
public sealed class LogOutboxTests : IDisposable
{
    // Nobody's address, because a name that ends in .test leads nowhere.
    private const string Address = "https://logs.example.test/issun/windows";
    private const string Copy = "1a2b3c4d5e6f7081";
    private const string RunLine = @"^==== Issun \S+, copy 1a2b3c4d5e6f7081, (Windows|macOS|Linux) \d+\.\d+\.\d+, UTC[+-]\d\d:\d\d$";
    private static readonly DateTime At = new(2026, 12, 23, 1, 15, 12);

    private readonly TempFolder _folder = new();
    private readonly StandInReceiver _receiver = new(Address);
    private readonly ManualClock _clock = new();
    private readonly string _path;
    private readonly LogOutbox _outbox;
    private string? _copy = Copy;

    public LogOutboxTests()
    {
        _path = _folder.File("shared.log");
        _outbox = new LogOutbox(Address, _path, () => _copy, _clock, _receiver);
    }

    public void Dispose()
    {
        // The log is one for the whole process, so no test leaves an outbox in it.
        Log.UseOutbox(null, soFar: false);
        _folder.Dispose();
    }

    private void Add(LogText line) => _outbox.Add(new LogEntry(At, line.Full, line.Shared));

    private Task Written() => _outbox.Written().WaitAsync(TimeSpan.FromSeconds(10));

    // Only the file whose date says when the last try was is left, with nothing in it.
    private void AssertNothingWaits() =>
        Assert.Equal([(_path + ".sending", 0L)], new DirectoryInfo(_folder.Path).GetFiles().Select(f => (f.FullName, f.Length)));

    [Fact]
    public async Task A_log_goes_without_its_private_values_and_then_nothing_waits()
    {
        var title = "Some Years";
        Add($"[http] listening on port {8787}");
        Add($"[rpc] {title}");

        Assert.True(await _outbox.SendAsync());

        Assert.Equal(3, _receiver.Log.Length);
        Assert.Matches(RunLine, _receiver.Log[0]);
        Assert.Equal(["2026-12-23T01:15:12  [http] listening on port 8787", "2026-12-23T01:15:12  [rpc] <private>"], _receiver.Log[1..]);
        AssertNothingWaits();
    }

    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.TemporaryRedirect)]
    [InlineData(null)]
    public async Task A_log_that_didnt_arrive_goes_with_the_next_one(HttpStatusCode? answer)
    {
        if (answer is { } status)
            _receiver.Answer = status;
        else
            _receiver.Meanwhile = () => throw new HttpRequestException("No such host is known.");
        Add($"one");
        Assert.False(await _outbox.SendAsync());
        Add($"two");
        Assert.False(await _outbox.SendAsync());

        (_receiver.Answer, _receiver.Meanwhile) = (HttpStatusCode.OK, () => { });
        Add($"three");
        Assert.True(await _outbox.SendAsync());

        Assert.Equal(["one", "two", "three"], _receiver.Log.Where(l => !l.StartsWith("====", StringComparison.Ordinal)).Select(l => l[21..]));
        AssertNothingWaits();
    }

    [Fact]
    public async Task An_answer_that_names_another_address_isnt_followed()
    {
        var builder = WebApplication.CreateEmptyBuilder(new());
        builder.WebHost.UseKestrelCore().ConfigureKestrel(options => options.Listen(IPAddress.Loopback, 0));
        await using var server = builder.Build();
        // The other address answers 200, as if it were the receiver and had the log.
        server.Run(context =>
        {
            if (context.Request.Path == "/")
                context.Response.Redirect("/other", permanent: false, preserveMethod: true);
            return Task.CompletedTask;
        });
        await server.StartAsync();
        using var http = new HttpClient(LogOutbox.NewHandler());

        using var answer = await http.PostAsync(server.Urls.Single(), new StringContent("a log"));

        Assert.Equal(HttpStatusCode.TemporaryRedirect, answer.StatusCode);
    }

    [Fact]
    public async Task A_line_written_while_a_log_is_on_its_way_goes_with_the_next_one()
    {
        _receiver.Meanwhile = () => Add($"meanwhile");
        Add($"one");
        Assert.True(await _outbox.SendAsync());
        Assert.EndsWith("one", _receiver.Log[^1], StringComparison.Ordinal);

        _receiver.Meanwhile = () => { };
        Assert.True(await _outbox.SendAsync());
        Assert.Equal(2, _receiver.Log.Length);
        Assert.Matches(RunLine, _receiver.Log[0]);
        Assert.EndsWith("meanwhile", _receiver.Log[1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Each_run_names_itself()
    {
        Add($"one");
        await Written();
        var next = new LogOutbox(Address, _path, () => Copy, _clock, _receiver);
        next.Add(new LogEntry(At, "two", "two"));

        Assert.True(await next.SendAsync());

        Assert.Equal(4, _receiver.Log.Length);
        Assert.Matches(RunLine, _receiver.Log[0]);
        Assert.Matches(RunLine, _receiver.Log[2]);
    }

    [Fact]
    public async Task Past_the_limit_the_older_half_goes()
    {
        // 10 bytes a line, and one line more than fits.
        await File.WriteAllLinesAsync(_path + ".sending",
            Enumerable.Range(0, LogOutbox.MaxBytes / 10).Select(i => i.ToString("D8").PadRight(10 - Environment.NewLine.Length)));
        Add($"newest");

        Assert.True(await _outbox.SendAsync());

        Assert.InRange(_receiver.Bytes, LogOutbox.MaxBytes / 2 - 200, LogOutbox.MaxBytes / 2 + 200);
        Assert.Matches(RunLine, _receiver.Log[0]);
        Assert.Matches(@"^000500\d\d ?$", _receiver.Log[1]);
        Assert.EndsWith("newest", _receiver.Log[^1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_full_file_goes_before_the_one_after_it()
    {
        var filler = new string('x', 1000);
        for (var i = 0; i < 700; i++)
            Add($"{i} {filler:public}");

        Assert.True(await _outbox.SendAsync());

        var numbers = _receiver.Log.Where(l => !l.StartsWith("====", StringComparison.Ordinal)).Select(l => int.Parse(l.Split(' ')[2]));
        Assert.Equal(Enumerable.Range(0, 700), numbers);
        AssertNothingWaits();
    }

    [Fact]
    public async Task A_no_deletes_everything_that_waits()
    {
        _receiver.Answer = HttpStatusCode.InternalServerError;
        Add($"one");
        Assert.False(await _outbox.SendAsync());
        Add($"two");
        await Written();
        Assert.Equal(2, Directory.GetFiles(_folder.Path).Length);

        await _outbox.DeleteAsync();
        Assert.Empty(Directory.GetFiles(_folder.Path));

        // A try that was just about to start when the no came.
        Assert.False(await _outbox.SendAsync());
        Assert.Empty(Directory.GetFiles(_folder.Path));
    }

    [Fact]
    public async Task A_no_stops_a_log_on_its_way()
    {
        var no = Task.CompletedTask;
        _receiver.Meanwhile = () => no = _outbox.DeleteAsync();
        Add($"one");
        using var log = Log.Capture();

        Assert.False(await _outbox.SendAsync());
        await no;

        Assert.Empty(_receiver.Log);
        Assert.Empty(Directory.GetFiles(_folder.Path));
        Assert.Equal("[log] stopped sending the log, because sharing it was turned off", Assert.Single(log.Lines));
    }

    [Fact]
    public async Task A_no_that_comes_with_the_receivers_answer_leaves_no_file()
    {
        var no = Task.CompletedTask;
        _receiver.Afterwards = () => no = _outbox.DeleteAsync();
        Add($"one");

        Assert.True(await _outbox.SendAsync());
        await no;

        Assert.Empty(Directory.GetFiles(_folder.Path));
    }

#if WINDOWS
    [Fact]
    public async Task A_file_that_cant_be_deleted_is_only_logged()
    {
        using var held = new FileStream(_path, FileMode.Create, FileAccess.Write, FileShare.None);
        using var log = Log.Capture();

        await _outbox.DeleteAsync();

        Assert.StartsWith("[log] couldn't delete the lines kept for the developer: ", Assert.Single(log.Lines), StringComparison.Ordinal);
    }
#endif

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task What_a_no_couldnt_delete_is_deleted_at_the_next_start(string? answer)
    {
        foreach (var end in new[] { "", ".old", ".sending" })
            await File.WriteAllTextAsync(_path + end, "left");

        await new LogOutbox(Address, _path, () => answer, _clock, _receiver).Written().WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Empty(Directory.GetFiles(_folder.Path));
    }

    [Fact]
    public async Task What_a_no_couldnt_delete_is_deleted_before_the_next_yes()
    {
        await _outbox.DeleteAsync();
        await File.WriteAllTextAsync(_path, "left");

        _outbox.StartOver();
        Add($"new");

        Assert.True(await _outbox.SendAsync());
        Assert.Equal(2, _receiver.Log.Length);
        Assert.Matches(RunLine, _receiver.Log[0]);
        Assert.EndsWith("new", _receiver.Log[1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_first_run_has_nothing_to_delete_and_logs_nothing()
    {
        // The log's folder may not be there yet.
        var outbox = new LogOutbox(Address, Path.Combine(_folder.File("later"), "shared.log"), () => null, _clock, _receiver);
        using var log = Log.Capture();

        await outbox.DeleteAsync();

        Assert.Empty(log.Lines);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Without_a_yes_it_sleeps(string? copy)
    {
        _copy = copy;
        Assert.Equal(Timeout.InfiniteTimeSpan, _outbox.Wait());
    }

    [Fact]
    public async Task A_yes_sends_at_once_even_right_after_the_last_log()
    {
        _copy = "";
        using var stop = new CancellationTokenSource();
        var running = _outbox.RunAsync(stop.Token);

        foreach (var line in new[] { "one", "two" })
        {
            _outbox.StartOver();
            Add($"{line:public}");
            _copy = Copy;
            _outbox.SendNow();
            Assert.True(await _receiver.Came.WaitAsync(TimeSpan.FromSeconds(10)));
            Assert.EndsWith(line, _receiver.Log[^1], StringComparison.Ordinal);

            // The next yes comes after a no.
            _copy = "";
            await _outbox.DeleteAsync();
        }

        await stop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running);
    }

    [Fact]
    public async Task The_next_log_goes_6_hours_after_one_that_arrived_and_an_hour_after_one_that_didnt()
    {
        Assert.Equal(TimeSpan.Zero, _outbox.Wait());
        Assert.True(await _outbox.SendAsync());
        Assert.Equal(TimeSpan.FromHours(6), _outbox.Wait());

        _clock.Advance(7 * 3600);
        Assert.Equal(TimeSpan.Zero, _outbox.Wait());
        _receiver.Answer = HttpStatusCode.ServiceUnavailable;
        Assert.False(await _outbox.SendAsync());
        Assert.Equal(TimeSpan.FromHours(1), _outbox.Wait());
    }

    [Theory]
    [InlineData(HttpStatusCode.NoContent)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task A_restart_waits_until_an_hour_after_the_last_try(HttpStatusCode answer)
    {
        _receiver.Answer = answer;
        await _outbox.SendAsync();

        // The file's date comes from the computer's clock, so this one starts there.
        var clock = new ManualClock(SystemClock.Instance.Now + 20 * 60);
        var next = new LogOutbox(Address, _path, () => Copy, clock, _receiver);

        Assert.InRange(next.Wait(), TimeSpan.FromMinutes(39), TimeSpan.FromMinutes(40.1));
        clock.Advance(41 * 60);
        Assert.Equal(TimeSpan.Zero, next.Wait());
    }

    [Fact]
    public async Task A_clock_set_back_holds_the_next_log_for_6_hours_at_most()
    {
        Assert.True(await _outbox.SendAsync());
        _clock.Advance(-365 * 24 * 3600);
        Assert.Equal(TimeSpan.FromHours(6), _outbox.Wait());
    }

#if WINDOWS
    [Fact]
    public async Task A_line_that_couldnt_be_written_is_counted_without_naming_the_file()
    {
        using (new FileStream(_path, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            Add($"lost");
            await Written();
        }
        Add($"two");

        Assert.True(await _outbox.SendAsync());

        Assert.EndsWith("  [log] 1 line before this one couldn't be written to this file: IOException 0x80070020", _receiver.Log[1], StringComparison.Ordinal);
        Assert.EndsWith("two", _receiver.Log[2], StringComparison.Ordinal);
    }
#endif

    [Fact]
    public async Task The_first_yes_covers_the_run_from_its_start_and_a_no_ends_it()
    {
        // The log is one for the whole process, so other tests' lines are in it too.
        var mark = Guid.NewGuid().ToString("N");
        Log.Write($"before {mark:public}");
        Log.UseOutbox(_outbox, soFar: true);
        Log.Write($"after {mark:public}");
        Log.UseOutbox(null, soFar: false);
        Log.Write($"later {mark:public}");

        Assert.True(await _outbox.SendAsync());

        Assert.Equal(["before", "after"], _receiver.Log.Where(l => l.EndsWith(mark, StringComparison.Ordinal)).Select(l => l.Split(' ')[2]));
    }
}
