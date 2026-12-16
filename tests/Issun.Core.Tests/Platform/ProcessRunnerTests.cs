using Issun.Core.Platform;

namespace Issun.Core.Tests.Platform;

/// <summary>
/// Real child processes: cmd.exe builtins or ping to 127.0.0.1 on Windows, and
/// sh builtins or sleep on the Mac. Nothing touches the network or Tailscale,
/// and on Windows all are started without a window.
/// </summary>
public class ProcessRunnerTests
{
#if WINDOWS
    private static readonly string Shell =
        Environment.GetEnvironmentVariable("ComSpec") is { Length: > 0 } comSpec ? comSpec : "cmd.exe";

    private static Task<ProcessResult> RunCmd(string script, TimeSpan timeout, CancellationToken ct = default) =>
        ProcessRunner.Instance.RunAsync(Shell, ["/d", "/c", script], timeout, ct);

    private const string PrintBothAndExitThree = "echo to-stdout& echo to-stderr 1>&2& exit /b 3";
    private const string PrintThenWait = "echo https://login.example/f/funnel& ping -n 30 127.0.0.1 >nul";
    // `set /p` reads a line from stdin; with stdin closed it returns at once.
    private const string AskThenFinish = "set /p answer=question? & echo done";
    private const string Wait = "ping -n 30 127.0.0.1 >nul";
#else
    private static Task<ProcessResult> RunCmd(string script, TimeSpan timeout, CancellationToken ct = default) =>
        ProcessRunner.Instance.RunAsync("/bin/sh", ["-c", script], timeout, ct);

    private const string PrintBothAndExitThree = "echo to-stdout; echo to-stderr 1>&2; exit 3";
    private const string PrintThenWait = "echo https://login.example/f/funnel; sleep 30";
    // `read` reads a line from stdin; with stdin closed it returns at once.
    private const string AskThenFinish = "read answer; echo done";
    private const string Wait = "sleep 30";
#endif

    [Fact]
    public async Task Output_error_and_exit_code_are_all_captured()
    {
        var result = await RunCmd(PrintBothAndExitThree, TimeSpan.FromSeconds(10));

        Assert.True(result.Started);
        Assert.False(result.TimedOut);
        Assert.Equal(3, result.ExitCode);
        Assert.False(result.Succeeded);
        Assert.Equal("to-stdout", result.StdOut.Trim());
        Assert.Equal("to-stderr", result.StdErr.Trim());
    }

    [Fact]
    public async Task A_clean_exit_succeeds()
    {
        var result = await RunCmd("echo ok", TimeSpan.FromSeconds(10));

        Assert.True(result.Succeeded);
        Assert.Equal(0, result.ExitCode);
    }

    [Fact]
    public async Task A_missing_program_is_reported_not_thrown()
    {
        var result = await ProcessRunner.Instance.RunAsync(
            Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "tailscale.exe"), [], TimeSpan.FromSeconds(5), default);

        Assert.False(result.Started);
        Assert.False(result.Succeeded);
        Assert.Null(result.ExitCode);
        Assert.False(string.IsNullOrWhiteSpace(result.StartError));
    }

    [Fact]
    public async Task A_timeout_kills_the_process_and_keeps_what_it_printed_first()
    {
        // The shape of `tailscale funnel` waiting on its enable link: print, then wait.
        var started = DateTime.UtcNow;
        var result = await RunCmd(PrintThenWait, TimeSpan.FromSeconds(1));

        Assert.True(result.Started);
        Assert.True(result.TimedOut);
        Assert.Null(result.ExitCode);
        Assert.False(result.Succeeded);
        Assert.Contains("https://login.example/f/funnel", result.StdOut);
        Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(15), "the wait was not cut short");
    }

    [Fact]
    public async Task Input_is_closed_so_a_prompt_cannot_wait_forever()
    {
        var result = await RunCmd(AskThenFinish, TimeSpan.FromSeconds(10));

        Assert.False(result.TimedOut);
        Assert.Contains("done", result.StdOut);
    }

    [Fact]
    public async Task Cancellation_throws_rather_than_reporting_a_timeout()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => RunCmd(Wait, TimeSpan.FromSeconds(20), cts.Token));
    }
}
