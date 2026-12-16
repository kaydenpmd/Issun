import AppKit
import SwiftUI

/// Issun for the Mac. It shows what a source sends, such as what's playing on a
/// phone, as Discord Rich Presence, as Issun does on Windows, laid out the way Mac
/// apps lay out the same things (the owner's rule of Dec 16, 2026). Windows' tray
/// icon and the window's Status section are a menu bar extra here, and Windows'
/// one long page is a settings window with a pane for each group of settings. The
/// receiver is the Windows app's own code, run as a program of its own (Receiver).
@main
struct IssunApp: App {
    @NSApplicationDelegateAdaptor(AppDelegate.self) private var delegate
    @AppStorage("showInMenuBar") private var showInMenuBar = true
    // Windows opens its setup window once ever, on the first run (UiState.SetupShown there).
    @AppStorage("setupShown") private var setupShown = false

    var body: some Scene {
        // Issun's picture as a template image (Assets), so macOS tints it, and a
        // menu rather than a popover, as the HIG's "Menu bar extras" asks.
        MenuBarExtra("Issun", image: "MenuBarIcon", isInserted: $showInMenuBar) {
            IssunMenu(receiver: delegate.receiver)
        }
        .menuBarExtraStyle(.menu)

        Settings {
            SettingsView(receiver: delegate.receiver, loginItem: delegate.loginItem, showInMenuBar: $showInMenuBar)
        }

        Window("Set Up Issun", id: SetupView.windowID) {
            SetupView(receiver: delegate.receiver, loginItem: delegate.loginItem)
        }
        .windowResizability(.contentSize)
        .defaultLaunchBehavior(setupShown ? .suppressed : .presented)
        // Only a first run opens it by itself, never the window left open at the last quit.
        .restorationBehavior(.disabled)
    }
}

@MainActor
final class AppDelegate: NSObject, NSApplicationDelegate {
    let receiver = Receiver(arguments: Receiver.demoArguments(ProcessInfo.processInfo.arguments))
    let loginItem = LoginItem()

    func applicationWillFinishLaunching(_ notification: Notification) {
        // Writing to a receiver that has just stopped would otherwise end Issun too.
        signal(SIGPIPE, SIG_IGN)
    }

    func applicationDidFinishLaunching(_ notification: Notification) {
        let info = Bundle.main.infoDictionary
        receiver.log("[ui] Issun for Mac \(info?["CFBundleShortVersionString"] as? String ?? "?") (\(info?["CFBundleVersion"] as? String ?? "?")) starting from \(Bundle.main.bundlePath), arguments: \(ProcessInfo.processInfo.arguments.dropFirst().joined(separator: " "))")
        // macOS opens a second copy only from another folder, or when told to.
        // One receiver can listen on Issun's port, so the second copy goes.
        let me = ProcessInfo.processInfo.processIdentifier
        if let id = Bundle.main.bundleIdentifier,
           NSRunningApplication.runningApplications(withBundleIdentifier: id).contains(where: { $0.processIdentifier != me }) {
            receiver.log("[ui] another copy of Issun is already running, so this one is quitting")
            NSApp.terminate(nil)
            return
        }
        receiver.start()
    }

    /// Opening Issun again while it runs brings back its menu bar extra, the way
    /// in to its settings, in case it was hidden.
    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows flag: Bool) -> Bool {
        receiver.log("[ui] opened again, so the menu bar extra is shown")
        UserDefaults.standard.set(true, forKey: "showInMenuBar")
        return false
    }

    /// The receiver saves and clears Discord as it stops, so Issun waits for it, five seconds at most.
    func applicationShouldTerminate(_ sender: NSApplication) -> NSApplication.TerminateReply {
        guard receiver.running else { return .terminateNow }
        Task {
            await receiver.stop()
            sender.reply(toApplicationShouldTerminate: true)
        }
        return .terminateLater
    }
}
