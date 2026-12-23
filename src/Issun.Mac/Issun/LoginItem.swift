import Observation
import ServiceManagement

/// Open at login, through the Mac's own list of login items, which System
/// Settings shows under General, then Login Items. Windows has its Run key. The
/// demo only remembers what's picked, as Windows' demo does, so a picture of it
/// leaves the Mac's login items alone.
@MainActor @Observable
final class LoginItem {
    private(set) var isOn = false
    private let demo: Bool

    // Nonisolated, so the app delegate can make it as its properties are made.
    nonisolated init(demo: Bool) {
        self.demo = demo
    }

    /// Reads it again, because System Settings can change it too. The app delegate
    /// asks for it as Issun starts and each time Issun becomes the active app.
    func refresh() {
        guard !demo else { return }
        isOn = SMAppService.mainApp.status == .enabled
    }

    /// Turns it on or off, and returns what to tell the person when the system refuses.
    func change(to on: Bool, receiver: Receiver) -> String? {
        guard !demo else {
            isOn = on
            receiver.log("[ui] open at login \(on ? "on" : "off", privacy: .public), unchanged in System Settings, because this is the demo")
            return nil
        }
        defer { refresh() }
        do {
            if on {
                try SMAppService.mainApp.register()
            } else {
                try SMAppService.mainApp.unregister()
            }
            receiver.log("[ui] open at login \(on ? "on" : "off", privacy: .public), now \(status, privacy: .public)")
            return nil
        } catch {
            receiver.log("[ui] couldn't turn open at login \(on ? "on" : "off", privacy: .public): \(error)")
            return "Issun couldn’t change its login item. \(error.localizedDescription)"
        }
    }

    /// The status's name, for the log.
    private var status: String {
        switch SMAppService.mainApp.status {
        case .enabled: "enabled"
        case .notRegistered: "not registered"
        case .requiresApproval: "waiting for approval in System Settings"
        case .notFound: "not found"
        @unknown default: "unknown"
        }
    }
}
