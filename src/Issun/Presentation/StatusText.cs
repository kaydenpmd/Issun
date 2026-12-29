using System.Globalization;
using Issun.Core;

namespace Issun.Presentation;

/// <summary>
/// One status row's words. It had a level for a colored dot beside the
/// row until Nov 16, 2026, when the owner had the dots removed ("remove the
/// colored dots gimmick from everywhere in the app"); the words are enough.
/// </summary>
public sealed record StatusLine(string Text);

/// <summary>
/// Issun's state as words, for the tray, the setup window and the main
/// window's InfoBars. Each describes the present. A reason that
/// belonged to a past moment is only shown while it is still the current state,
/// which is the rule Ammy's own status row was given (item 8 in Ammy's
/// CLAUDE.md) after a stale reason left its screen asserting something that had
/// stopped being true.
/// </summary>
public static class StatusText
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>
    /// Discord's state for the tray, which asks only while Discord isn't
    /// connected: the first sentence of <paramref name="problem"/>, the
    /// InfoBar's words, without its period. Those words stay through a
    /// reconnect (<see cref="DiscordProblem"/>), so the tooltip's line doesn't
    /// come and go with each try either.
    /// </summary>
    public static string Discord(DiscordStatus d, string? problem) =>
        FirstSentence(problem) ?? (d.State == DiscordLinkState.Connecting ? "Connecting to Discord…" : "Not connected to Discord");

    /// <summary>The receiver's state for the tray, which asks only while the receiver isn't listening.</summary>
    public static string Receiver(ServerStatus s) =>
        Present(s.Error) ?? string.Format(Inv, "Not listening on port {0}", s.Port);

    public static StatusLine Tailscale(TailscaleStatus? t, int port)
    {
        if (t is null)
            return new("Checking…");
        if (t.FunnelReachesIssun)
        {
            // Reaching Issun with a caveat, namely Funnel started in a terminal
            // without --bg, which works now and stops with that terminal, shows the
            // caveat, since that is the thing to act on.
            return Present(t.Detail) is { } caveat
                ? new(caveat)
                : new(string.Format(Inv, "Funnel is on for port {0}", port));
        }

        // The probe's own Detail says what to do next; these are only for a
        // probe that found something wrong and said nothing about it.
        var fallback =
            !t.Installed ? "Tailscale isn't installed" :
            !t.Running ? "Tailscale isn't running, or this PC isn't signed in" :
            !t.FunnelOn ? "Funnel is off, so nothing outside your tailnet can reach this PC" :
            string.Format(Inv, "Funnel is on, but not pointed at port {0}", port);
        return new(Present(t.Detail) ?? fallback);
    }

    /// <summary>
    /// Whether to offer "Turn on Funnel": whenever Funnel isn't cleanly
    /// reaching Issun, which includes reaching it from a terminal that will
    /// close. Only when Tailscale is installed and signed in, though. Before
    /// that the command can only fail, and the row already says what to do first.
    /// </summary>
    public static bool OfferFunnel(TailscaleStatus? t) =>
        t is { Installed: true, Running: true } && !Clean(t);

    // ─────────────── The main window's InfoBars ───────────────
    // Since Dec 16, 2026, the main window has no Status section. Discord, the
    // receiver and Tailscale each show an InfoBar at the top of the window
    // while something stops them from working, and nothing otherwise (the
    // owner: "i only want these things to show up as a banner if there's an
    // error. like how ammy tells you if it doesn't have music access"). Each
    // method gives an InfoBar's words, or null for no InfoBar.

    /// <summary>
    /// Why Discord isn't connected. A reconnect starts with Connecting, and
    /// <paramref name="showing"/>, the words on screen, stay through it, so the
    /// InfoBar doesn't close and open again between a lost connection and the
    /// next failed attempt. Microsoft asks that an InfoBar following the app's
    /// state not flash (Microsoft Learn, InfoBar, ms.date 2025-02-26). Before the
    /// first attempt and after the last, Discord's state has no reason, and
    /// nothing shows.
    /// </summary>
    public static string? DiscordProblem(DiscordStatus d, string? showing) => d.State switch
    {
        DiscordLinkState.Connected => null,
        DiscordLinkState.Connecting => showing,
        _ => Present(d.Detail),
    };

    /// <summary>
    /// Why the receiver isn't listening, while it isn't, and how to change the
    /// port when the port is why. Only the settings file changes it, since Dec
    /// 16, 2026 (the owner: "make it editable in the settings file only").
    /// Nothing while the receiver starts.
    /// </summary>
    public static string? ReceiverProblem(ServerStatus s)
    {
        if (s.Listening || Present(s.Error) is not { } error)
            return null;
        return s.PortUnavailable
            ? $"{error} To use another port, quit Issun, change \"port\" in {Paths.SettingsFile}, and open Issun again."
            : error;
    }

    /// <summary>What's wrong with Tailscale: nothing until Tailscale has been checked, and nothing while Funnel reaches Issun with nothing to add.</summary>
    public static string? TailscaleProblem(TailscaleStatus? t, int port) =>
        t is null || Clean(t) ? null : Tailscale(t, port).Text;

    /// <summary>
    /// Funnel reaches Issun, so what's wrong can only cause a problem later,
    /// such as Funnel started from a terminal that will close: InfoBar's
    /// Warning severity, "a condition that might cause a problem in the
    /// future". Anything else stops sources reaching Issun now, which is an Error.
    /// </summary>
    public static bool TailscaleProblemIsWarning(TailscaleStatus? t) => t is { FunnelReachesIssun: true };

    private static bool Clean(TailscaleStatus t) => t.FunnelReachesIssun && Present(t.Detail) is null;

    private static string? Present(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static string? FirstSentence(string? text)
    {
        if (Present(text) is not { } sentences)
            return null;
        var end = sentences.IndexOf(". ", StringComparison.Ordinal);
        return end < 0 ? sentences.TrimEnd('.') : sentences[..end];
    }
}
