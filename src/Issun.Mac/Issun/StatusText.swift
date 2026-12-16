import Foundation

/// What's wrong, with the rules of Windows' StatusText.cs. Since Dec 16, 2026,
/// Issun shows Discord, the receiver and Tailscale only while something stops
/// them from working (the owner: "i only want these things to show up as a banner
/// if there's an error"). Each problem describes the present. When the receiver
/// gives a detail, it says what to do next, so it takes the place of the plain words.
enum StatusText {
    /// Why Discord isn't connected. Nil while it is, and before Issun's first
    /// try, when the receiver gives no reason. While Issun tries again, the problem
    /// on show stays, so it doesn't vanish and come back with each try, as Windows
    /// keeps its InfoBar.
    static func discordProblem(_ d: Snapshot.Discord, showing: String?) -> String? {
        switch d.state {
        case "connected": nil
        case "connecting": showing
        default: present(d.detail)
        }
    }

    /// Why the receiver isn't listening, and how to change the port when the
    /// port is why. Only the settings file changes it, as on Windows since Dec
    /// 16, 2026 (the owner: "make it editable in the settings file only"). Nil
    /// while the receiver listens, and while it starts.
    static func receiverProblem(_ s: Snapshot.Server, settingsFile: String?) -> String? {
        guard !s.listening, let error = present(s.error) else { return nil }
        guard s.portUnavailable == true, let settingsFile else { return error }
        return "\(error) To use another port, quit Issun, change “port” in \(settingsFile), and open Issun again."
    }

    /// What Tailscale still needs. Nil while Funnel reaches Issun with nothing to
    /// add, and while Issun hasn't asked Tailscale yet.
    static func tailscaleProblem(_ t: Snapshot.Tailscale?, port: Int) -> String? {
        guard let t, !(t.funnelOn && t.funnelTargetsPort && present(t.detail) == nil) else { return nil }
        return tailscale(t, port: port)
    }

    /// Tailscale's state as a sentence, for its problem and the setup window.
    static func tailscale(_ t: Snapshot.Tailscale?, port: Int) -> String {
        guard let t else { return "Checking…" }
        // Funnel reaching Issun with a caveat, such as a Funnel started in a
        // terminal that will close, shows the caveat, the thing to act on.
        if t.funnelOn && t.funnelTargetsPort {
            return present(t.detail) ?? "Funnel is on for port \(port)"
        }
        let plain =
            !t.installed ? "Tailscale isn’t installed" :
            !t.running ? "Tailscale isn’t running, or this Mac isn’t signed in" :
            !t.funnelOn ? "Funnel is off, so nothing outside your tailnet can reach this Mac" :
            "Funnel is on, but not pointed at port \(port)"
        return present(t.detail) ?? plain
    }

    /// Whether to offer Turn On Funnel, as Windows' OfferFunnel: whenever Funnel
    /// isn't cleanly reaching Issun, once Tailscale is installed and signed in.
    /// Before that, the command can only fail.
    static func offerFunnel(_ t: Snapshot.Tailscale?) -> Bool {
        guard let t, t.installed, t.running else { return false }
        return !(t.funnelOn && t.funnelTargetsPort) || present(t.detail) != nil
    }

    static func present(_ text: String?) -> String? {
        guard let text = text?.trimmingCharacters(in: .whitespacesAndNewlines), !text.isEmpty else { return nil }
        return text
    }
}

/// What's wrong now, for the top of the General pane and the menu. Each is nil
/// while all is well.
struct Problems: Equatable {
    var discord: String?
    var receiver: String?
    var tailscale: String?

    var any: Bool { discord != nil || receiver != nil || tailscale != nil }
}

/// The menu's lines, short and in title-style capitals, as menu items are (HIG,
/// Menus). The menu shows a problem's line only while there's a problem, so these
/// name only what's wrong. The General pane has the problems as sentences.
enum MenuText {
    /// What's playing, cut at 60 characters, because a menu is as wide as its
    /// longest item. No system value gives a menu item's longest title.
    static func nowPlaying(_ s: Snapshot?) -> String {
        guard let track = s?.track else { return "Not Playing" }
        let line = "\(track.title) · \(track.artist)"
        return line.count > 60 ? String(line.prefix(59)) + "…" : line
    }

    static func discord(_ d: Snapshot.Discord) -> String {
        d.state == "connecting" ? "Connecting…" : "Not Connected"
    }

    static func receiver(_ s: Snapshot.Server) -> String {
        "Not Listening on Port \(s.port)"
    }

    static func tailscale(_ t: Snapshot.Tailscale?, port: Int) -> String {
        guard let t else { return "Checking…" }
        if t.funnelOn && t.funnelTargetsPort {
            return "Funnel Is Temporary"
        }
        return !t.installed ? "Not Installed" :
            !t.running ? "Not Running or Signed Out" :
            !t.funnelOn ? "Funnel Is Off" :
            "Funnel Isn’t on Port \(port)"
    }
}
