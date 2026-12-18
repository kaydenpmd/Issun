using System.Globalization;
using System.Runtime.InteropServices;
using Issun.Core;
using Issun.Core.Demo;
using Issun.Core.Host;
using Issun.Core.Receiver;

// The Mac app's receiver. ReceiverLoop says what it and the app say to each other.
//
//   issun-receiver                  the receiver
//   issun-receiver --demo           the demo host: made-up data, receives nothing, sends nothing to Discord
//     [--demo-phase N]              start the demo's script at step N
//     [--demo-tailscale N]          0 not installed, 1 not signed in, 2 Funnel off, 3 Funnel on
//
// The demo keeps its log and lock in its own temp folder, as the Windows demo
// keeps out of Issun's data folders, so the app's screenshots never touch the
// real receiver's files.

var demo = args.Contains("--demo");
var folder = demo ? DemoHost.Folder : Paths.ConfigDir;
Log.UseFile(demo ? Path.Combine(DemoHost.Folder, "issun.log") : Paths.LogFile);
Log.Write($"[receiver] {IssunInfo.Wire} starting as process {Environment.ProcessId}" +
    (args.Length > 0 ? $" with {string.Join(' ', args)}" : ""));

AppDomain.CurrentDomain.UnhandledException += (_, e) =>
{
    Log.Write($"[receiver] crashed: {e.ExceptionObject}");
    Log.Flush();
};
TaskScheduler.UnobservedTaskException += (_, e) =>
{
    Log.Write($"[receiver] a background task failed unobserved: {e.Exception.GetBaseException().Message}");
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
    Log.Write("[receiver] stopped by SIGTERM");
    Environment.Exit(143);
});

using var instance = ReceiverLock.TryTake(Path.Combine(folder, "receiver.lock"));
if (instance is null)
{
    Log.Write("[receiver] another receiver is already running for this user, so this one is stopping");
    using var output = Console.OpenStandardOutput();
    output.Write("{\"event\":\"alreadyRunning\"}\n"u8);
    Log.Flush();
    return 3;
}

try
{
    await using IIssunHost host = demo
        ? new DemoHost(startPhase: Number("--demo-phase") ?? 0, tailscaleState: Number("--demo-tailscale"))
        : new IssunHost();
    using var input = new StreamReader(Console.OpenStandardInput());
    using var output = Console.OpenStandardOutput();
    await new ReceiverLoop(host, input, output).RunAsync();
    Log.Write("[receiver] stopped");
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
    Log.Write($"[receiver] ignoring {name}, which takes a number");
    return null;
}
