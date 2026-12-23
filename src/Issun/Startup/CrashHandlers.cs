using Issun.Core;
using Issun.Platform;
using Microsoft.UI.Xaml;

namespace Issun.Startup;

/// <summary>
/// Last-chance handlers. Silent failure is the Ammy project's recurring bug.
/// Three times a failure path logged nothing and the empty log read as
/// "working". A tray app that vanishes without a word is the same bug
/// with no window to show it. So every unexpected exception is written to the log
/// with its stack, and the person is told once, instead of Issun disappearing.
/// </summary>
public static class CrashHandlers
{
    private static int _boxOpen;
    private static bool _quiet;

    /// <param name="quiet">No message boxes, for --screenshot, which runs unattended and must never put a window on the desktop.</param>
    public static void Install(Application app, bool quiet)
    {
        _quiet = quiet;

        // UI thread. Handled, so one bad refresh doesn't take the receiver down
        // with it. The host keeps running and the window keeps working.
        app.UnhandledException += (_, e) =>
        {
            Report("on the window's thread", e.Exception, fatal: false);
            e.Handled = true;
        };

        // Any other thread. The runtime ends the process after this returns;
        // all that can be done is to leave a record and say so.
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            Report("in the background", e.ExceptionObject as Exception, fatal: e.IsTerminating);

        // A faulted task nobody awaited. Not fatal, and not worth a message
        // box, but never silent.
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Log.Write($"[ui] unobserved task error: {Describe(e.Exception)}");
            e.SetObserved();
        };
    }

    private static void Report(string where, Exception? ex, bool fatal)
    {
        var text = ex is null ? $"unknown error" : Describe(ex);
        Log.Write($"[ui] unhandled error {where:public}{(fatal ? ", Issun is closing" : ""):public}: {text}");
        if (ex?.StackTrace is { Length: > 0 } stack)
            Log.Write(new LogText(Tagged(stack.Trim()), Tagged(LogText.Trace(ex))));
        // The runtime ends the process without raising ProcessExit, where the
        // log is otherwise written out, so the lines go to the file now.
        if (fatal)
            Log.Flush();

        if (_quiet)
            return;

        // One box at a time. An error that repeats on every refresh would
        // otherwise stack a new box four times a second. Repeats while one is
        // open are still logged above.
        if (Interlocked.Exchange(ref _boxOpen, 1) == 1)
            return;
        try
        {
            // The log has the error's own text, so the box names the log. Only
            // a demo, which keeps no log file, shows the text itself.
            var details = Log.FilePath is { } path ? $"The details are in {path}." : ex?.Message;
            var message = fatal
                ? "Issun ran into a problem and has to close. To start it again, open it from the Start menu."
                : "Issun ran into a problem, but it's still running. Something might not have updated.";
            DesktopShell.Message(details is null ? message : $"{message}\n\n{details}", "Issun", DesktopShell.Icon.Error);
        }
        catch (Exception boxError)
        {
            Log.Write($"[ui] couldn't show the error message: {boxError:message}");
        }
        finally
        {
            Volatile.Write(ref _boxOpen, 0);
        }
    }

    private static string Tagged(string lines) => "[ui] " + lines.Replace(Environment.NewLine, Environment.NewLine + "[ui] ");

    /// <summary>"TypeName: message", unwrapping the AggregateException a task failure arrives in.</summary>
    public static LogText Describe(Exception ex)
    {
        // An AggregateException's own message is "One or more errors occurred",
        // which says nothing; the first inner one is the actual failure.
        if (ex is AggregateException { InnerExceptions.Count: > 0 } agg)
            ex = agg.Flatten().InnerExceptions[0];
        return $"{ex:type}";
    }
}
