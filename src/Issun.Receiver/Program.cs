using System.Globalization;
using System.Runtime.InteropServices;
using Issun.Core;
using Issun.Core.Demo;
using Issun.Core.Host;
using Issun.Core.Platform;
using Issun.Core.Receiver;

// The receiver of the Mac app and the Linux app. ReceiverLoop says what it and
// the app say to each other.
//
//   issun-receiver                  the receiver
//   issun-receiver --demo           the demo host: made-up data, receives nothing, sends nothing to Discord
//     [--demo-phase N]              start the demo's script at step N
//     [--demo-tailscale N]          0 not installed, 1 not signed in, 2 Funnel off, 3 Funnel on
//     [--demo-sources N]            how many sources are connected, 1 unless given, 6 at most
//   issun-receiver --probe-sandbox  prints what this sandbox reaches of Discord and tailscaled, and stops
//
// The demo keeps its log and lock in its own temp folder, as the Windows demo
// keeps out of Issun's data folders, so the app's screenshots never touch the
// real receiver's files.
//
// In the Linux app's Flatpak, the receiver stops with exit code 75 when a new
// sandbox reaches Discord or tailscaled and this one can't, and the window
// starts it again (FlatpakSandbox).

if (args.Contains(FlatpakSandbox.ProbeArgument))
{
    // Another receiver asked from its own sandbox. No log and no lock: that
    // receiver logs what this one found.
    Console.Out.Write(FlatpakSandbox.Describe(await FlatpakSandbox.LookAsync(discord: true, tailscale: true, CancellationToken.None)));
    return 0;
}

var demo = args.Contains("--demo");
var folder = demo ? DemoHost.Folder : Paths.ConfigDir;
Log.UseFile(demo ? Path.Combine(DemoHost.Folder, "issun.log") : Paths.LogFile);
Log.Write($"[receiver] {IssunInfo.Wire:public} starting as process {Environment.ProcessId}{(args.Length > 0 ? " with " : ""):public}{string.Join(' ', args)}");

AppDomain.CurrentDomain.UnhandledException += (_, e) =>
{
    Log.Write($"[receiver] crashed: {e.ExceptionObject}");
    Log.Flush();
};
TaskScheduler.UnobservedTaskException += (_, e) =>
{
    Log.Write($"[receiver] a background task failed unobserved: {e.Exception.GetBaseException():message}");
    e.SetObserved();
};
// Since .NET 10, the runtime leaves SIGTERM to the system, which ends the
// process at once without raising ProcessExit, and ProcessExit is where Log
// writes the lines still queued. So the handler logs why the receiver stopped
// and ends it with Environment.Exit, which raises ProcessExit, as Microsoft's
// notes on the change suggest. The app sends SIGTERM to a receiver that hasn't
// stopped within five seconds of being asked (Receiver.swift). 143 is the
// status a shell reports for a process that SIGTERM ended.
using var sigterm = PosixSignalRegistration.Create(PosixSignal.SIGTERM, _ =>
{
    Log.Write($"[receiver] stopped by SIGTERM");
    Environment.Exit(143);
});

using var instance = ReceiverLock.TryTake(Path.Combine(folder, "receiver.lock"));
if (instance is null)
{
    Log.Write($"[receiver] another receiver is already running for this user, so this one is stopping");
    using var output = Console.OpenStandardOutput();
    output.Write("{\"event\":\"alreadyRunning\"}\n"u8);
    Log.Flush();
    return 3;
}

try
{
    await using IIssunHost host = demo
        ? new DemoHost(startPhase: Number("--demo-phase") ?? 0, tailscaleState: Number("--demo-tailscale"),
            sources: Number("--demo-sources") ?? 1)
        : new IssunHost();
    using var input = new StreamReader(Console.OpenStandardInput());
    using var output = Console.OpenStandardOutput();
    var watch = !demo && OperatingSystem.IsLinux() && FlatpakSandbox.Inside
        ? new SandboxWatch(
            discordConnected: () => host.Snapshot.Discord.State == DiscordLinkState.Connected,
            tailscaleRunning: () => host.Snapshot.Tailscale is { Running: true })
        : null;
    var loop = new ReceiverLoop(host, input, output, watch is null ? null : watch.Nudge);
    var running = loop.RunAsync();
    if (watch is not null)
    {
        Log.Write($"[sandbox] in Flatpak's sandbox: while Discord or tailscaled can't be reached, a new sandbox checks for them every 15 s");
        using var stopWatching = new CancellationTokenSource();
        var watching = watch.RunAsync(stopWatching.Token);
        if (await Task.WhenAny(running, watching) == watching && await watching is { } reason)
        {
            // The host stops as this returns, which frees the port and the
            // lock for the receiver the window starts next. The loop is still
            // reading the app's input, and ends with the process.
            Log.Write($"[sandbox] {reason}: stopping, for the window to start the receiver again");
            loop.StopSending();
            return FlatpakSandbox.RestartExitCode;
        }
        stopWatching.Cancel();
        await watching;
    }
    await running;
    Log.Write($"[receiver] stopped");
    return 0;
}
catch (Exception ex)
{
    Log.Write($"[receiver] stopped by an error: {ex}");
    return 1;
}
finally
{
    Log.Flush();
}

int? Number(string name)
{
    var at = Array.IndexOf(args, name);
    if (at < 0)
        return null;
    if (at + 1 < args.Length && int.TryParse(args[at + 1], NumberStyles.None, CultureInfo.InvariantCulture, out var n))
        return n;
    Log.Write($"[receiver] ignoring {name:public}, which takes a number");
    return null;
}
