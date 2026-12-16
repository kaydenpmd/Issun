import Foundation

/// The four statuses as sentences, for the Status pane, with the rules of Windows'
/// StatusText.cs. Each describes the present. When the receiver gives a detail, it
/// says what to do next, so it takes the place of the plain words.
enum StatusText {
    static func source(_ s: Snapshot, now: Date) -> String {
        guard s.lastCheckinAt > 0 else { return "Waiting for the first push" }
        let last = Date(timeIntervalSince1970: s.lastCheckinAt)
        // phoneSilent is the receiver's verdict, as on Windows, so the window and
        // the check-in history never disagree about whether the source went quiet.
        if s.phoneSilent {
            return "Quiet since \(moment(last, now: now))"
        }
        return "Checking in, last push \(ago(last, now: now))"
    }

    static func discord(_ d: Snapshot.Discord) -> String {
        switch d.state {
        case "connected":
            return present(d.user).map { "Connected as \($0)" } ?? "Connected"
        case "connecting":
            return present(d.detail) ?? "Connecting…"
        default:
            return present(d.detail) ?? "Not connected"
        }
    }

    static func receiver(_ s: Snapshot.Server) -> String {
        s.listening ? "Listening on port \(s.port)" : present(s.error) ?? "Not listening on port \(s.port)"
    }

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

    /// "3:04 PM" today, and the month and day too on another day, in the Mac's own formats.
    static func moment(_ date: Date, now: Date) -> String {
        Calendar.current.isDate(date, inSameDayAs: now)
            ? date.formatted(date: .omitted, time: .shortened)
            : date.formatted(.dateTime.month(.wide).day().hour().minute())
    }

    /// "12 sec. ago", in the Mac's own words.
    static func ago(_ date: Date, now: Date) -> String {
        let formatter = RelativeDateTimeFormatter()
        formatter.unitsStyle = .abbreviated
        // Numeric, because the named style says "now" in the first second, and
        // "last push now" isn't a sentence.
        formatter.dateTimeStyle = .numeric
        return formatter.localizedString(for: date, relativeTo: now)
    }

    static func present(_ text: String?) -> String? {
        guard let text = text?.trimmingCharacters(in: .whitespacesAndNewlines), !text.isEmpty else { return nil }
        return text
    }
}

/// The statuses as the menu shows them, short and in title-style capitals, as
/// menu items are (HIG, Menus). The Status pane has the sentences.
enum MenuText {
    /// What's playing, cut at 60 characters, because a menu is as wide as its
    /// longest item. No system value gives a menu item's longest title.
    static func nowPlaying(_ s: Snapshot?) -> String {
        guard let track = s?.track else { return "Not Playing" }
        let line = "\(track.title) · \(track.artist)"
        return line.count > 60 ? String(line.prefix(59)) + "…" : line
    }

    static func source(_ s: Snapshot, now: Date) -> String {
        guard s.lastCheckinAt > 0 else { return "Waiting for the First Push" }
        if s.phoneSilent {
            return "Quiet Since \(StatusText.moment(Date(timeIntervalSince1970: s.lastCheckinAt), now: now))"
        }
        return "Checking In"
    }

    static func discord(_ d: Snapshot.Discord) -> String {
        switch d.state {
        case "connected":
            return StatusText.present(d.user).map { "Connected as \($0)" } ?? "Connected"
        case "connecting":
            return "Connecting…"
        default:
            return "Not Connected"
        }
    }

    static func receiver(_ s: Snapshot.Server) -> String {
        s.listening ? "Listening on Port \(s.port)" : "Not Listening on Port \(s.port)"
    }

    static func tailscale(_ t: Snapshot.Tailscale?, port: Int) -> String {
        guard let t else { return "Checking…" }
        if t.funnelOn && t.funnelTargetsPort {
            return StatusText.present(t.detail) == nil ? "Funnel Is On for Port \(port)" : "Funnel Is Temporary"
        }
        return !t.installed ? "Not Installed" :
            !t.running ? "Not Running or Signed Out" :
            !t.funnelOn ? "Funnel Is Off" :
            "Funnel Isn’t on Port \(port)"
    }
}
