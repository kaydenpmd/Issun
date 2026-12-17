import Observation
import ServiceManagement

/// Open at login, through the Mac's own list of login items, which System
/// Settings shows under General, then Login Items. Windows has its Run key.
@MainActor @Observable
final class LoginItem {
    private(set) var isOn = SMAppService.mainApp.status == .enabled

    /// System Settings can change it too, so a window that shows it reads it again.
    func refresh() {
        isOn = SMAppService.mainApp.status == .enabled
    }

    /// The status's name, for the log.
    var status: String {
        switch SMAppService.mainApp.status {
        case .enabled: "enabled"
        case .notRegistered: "not registered"
        case .requiresApproval: "waiting for approval in System Settings"
        case .notFound: "not found"
        @unknown default: "unknown"
        }
    }

    /// Throws what the system throws.
    func set(_ on: Bool) throws {
        defer { refresh() }
        if on {
            try SMAppService.mainApp.register()
        } else {
            try SMAppService.mainApp.unregister()
        }
    }
}
