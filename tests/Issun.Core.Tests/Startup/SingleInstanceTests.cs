using Issun.Startup;

namespace Issun.Core.Tests.Startup;

/// <summary>
/// Windows' real named mutex and events, under a name of each test's own, so
/// no test reaches an Issun that's running.
/// </summary>
public class SingleInstanceTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private readonly string _scope = $"IssunTests-{Guid.NewGuid():N}";

    /// <summary>
    /// A launch on a thread of its own, as each process has, because a mutex
    /// belongs to the thread that took it.
    /// </summary>
    private sealed class Launch
    {
        private readonly Thread _thread;

        public Launch(string scope, bool byHand = true)
        {
            _thread = new Thread(() => Instance = SingleInstance.TryAcquire(scope, signalExisting: byHand)) { IsBackground = true };
            _thread.Start();
        }

        /// <summary>Null while the launch waits, and when another copy is the one instance.</summary>
        public SingleInstance? Instance { get; private set; }

        public void Finish() => Assert.True(_thread.Join(Patience), "the launch was still waiting");
    }

    private static void WaitForLine(Log.LogCapture log, string text) =>
        Assert.True(SpinWait.SpinUntil(() => log.Lines.Any(line => line.Contains(text)), Patience), $"no line had \"{text}\"");

    [Fact]
    public void A_second_launch_asks_the_first_copy_for_its_window()
    {
        using var first = SingleInstance.TryAcquire(_scope, signalExisting: true)!;
        using var asked = new ManualResetEventSlim();
        first.Listen(asked.Set);

        var second = new Launch(_scope);

        second.Finish();
        Assert.Null(second.Instance);
        Assert.True(asked.Wait(Patience));
    }

    [Fact]
    public void A_launch_while_the_first_copy_quits_starts_in_its_place()
    {
        using var log = Log.Capture();
        using var first = SingleInstance.TryAcquire(_scope, signalExisting: true)!;
        first.Listen(() => { });
        first.StartQuitting();

        var second = new Launch(_scope);
        WaitForLine(log, "waits for it");
        Assert.Null(second.Instance);
        first.Dispose();

        second.Finish();
        Assert.NotNull(second.Instance);
        second.Instance.Dispose();
    }

    /// <summary>The person opens Issun again when nothing has come up yet.</summary>
    [Fact]
    public void A_third_launch_asks_the_one_that_waits_for_its_window()
    {
        using var log = Log.Capture();
        using var first = SingleInstance.TryAcquire(_scope, signalExisting: true)!;
        first.StartQuitting();
        var second = new Launch(_scope, byHand: false);
        WaitForLine(log, "waits for it");

        var third = new Launch(_scope);
        third.Finish();
        Assert.Null(third.Instance);

        first.Dispose();
        second.Finish();
        using var asked = new ManualResetEventSlim();
        second.Instance!.Listen(asked.Set);
        Assert.True(asked.Wait(Patience));
        second.Instance.Dispose();
    }

    /// <summary>A thread that ends without letting the mutex go leaves it as a process that crashes does.</summary>
    [Fact]
    public void A_launch_starts_when_the_first_copy_crashes_while_it_quits()
    {
        var first = new Launch(_scope);
        first.Finish();
        first.Instance!.StartQuitting();

        var second = new Launch(_scope);

        second.Finish();
        Assert.NotNull(second.Instance);
        second.Instance.Dispose();
        first.Instance.Dispose();
    }

    /// <summary>The update waits for the mutex to go, which a launch that waited for it would keep.</summary>
    [Fact]
    public void A_launch_while_an_update_waits_does_not_wait_too()
    {
        using var first = SingleInstance.TryAcquire(_scope, signalExisting: true)!;
        using var asked = new ManualResetEventSlim();
        first.ListenForQuit(asked.Set);
        var hasQuit = false;
        var update = new Thread(() => hasQuit = SingleInstance.AskRunningToQuit(_scope, Patience)) { IsBackground = true };
        update.Start();
        Assert.True(asked.Wait(Patience));
        first.StartQuitting();

        var second = new Launch(_scope);
        second.Finish();
        Assert.Null(second.Instance);
        first.Dispose();

        Assert.True(update.Join(Patience));
        Assert.True(hasQuit);
    }
}
