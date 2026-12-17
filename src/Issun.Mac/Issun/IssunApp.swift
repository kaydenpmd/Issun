import AppKit
import SwiftUI

/// Issun for the Mac. It shows what a source sends, such as what's playing on a
/// phone, as Discord Rich Presence, as Issun does on Windows, laid out the way Mac
/// apps lay out the same things (the owner's rule of Dec 16, 2026). Windows' tray
/// icon is a menu bar extra here, and Windows' one long page is a settings window
/// with a pane for each group of settings, its InfoBars rows at the top of General. The
/// receiver is the Windows app's own code, run as a program of its own (Receiver).
@main
struct IssunApp: App {
    @NSApplicationDelegateAdaptor(AppDelegate.self) private var delegate
    @AppStorage("showInMenuBar") private var showInMenuBar = true

    var body: some Scene {
        // Issun's picture as a template image (Assets), so macOS tints it, and a
        // menu rather than a popover, as the HIG's "Menu bar extras" asks.
        MenuBarExtra("Issun", image: "MenuBarIcon", isInserted: $showInMenuBar) {
            IssunMenu(receiver: delegate.receiver)
        }
        .menuBarExtraStyle(.menu)

        Settings {
            SettingsView(receiver: delegate.receiver, loginItem: delegate.loginItem,
                         showInMenuBar: $showInMenuBar, openSetup: delegate.showSetup)
        }
    }
}

@MainActor
final class AppDelegate: NSObject, NSApplicationDelegate, NSWindowDelegate {
    let receiver = Receiver(arguments: Receiver.demoArguments(ProcessInfo.processInfo.arguments))
    let loginItem = LoginItem()
    private var setupWindow: NSWindow?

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
        // Windows opens its setup window once ever, on the first run (UiState.SetupShown there).
        if !UserDefaults.standard.bool(forKey: "setupShown") {
            showSetup()
        }
    }

    /// Setup, which opens by itself on the first run and from Set Up Again… in
    /// Settings. It's an AppKit window around SetupView, because a SwiftUI Window
    /// scene marked to open at launch didn't open in this app, which has no Dock
    /// icon, and closing Settings then quit the app (run 49915651048, Dec 16, 2026).
    func showSetup() {
        let first = !UserDefaults.standard.bool(forKey: "setupShown")
        if setupWindow == nil {
            let content = NSHostingController(
                rootView: SetupView(receiver: receiver, loginItem: loginItem) { [weak self] in
                    self?.setupWindow?.close()
                })
            let window = NSWindow(contentViewController: content)
            window.title = "Set Up Issun"
            // Its size is its content's, so it has no resize control.
            window.styleMask = [.titled, .closable, .miniaturizable]
            window.isReleasedWhenClosed = false
            window.delegate = self
            // The window takes its content's size only as it opens, so it's
            // given that size first, for center() to place. Centered while still
            // small, it opened at x 799 on a 1600-point screen and grew from its
            // bottom left corner to the top of the screen (run 49944562616).
            window.setContentSize(content.view.fittingSize)
            window.center()
            setupWindow = window
        }
        UserDefaults.standard.set(true, forKey: "setupShown")
        receiver.log("[setup] window opened\(first ? " for the first time" : "")")
        // An app with no Dock icon comes forward first, or its window opens behind.
        NSApp.activate()
        setupWindow?.makeKeyAndOrderFront(nil)
    }

    func windowWillClose(_ notification: Notification) {
        if (notification.object as? NSWindow) === setupWindow {
            receiver.log("[setup] window closed")
        }
    }

    /// Issun keeps receiving with every window closed, as it does on Windows.
    func applicationShouldTerminateAfterLastWindowClosed(_ sender: NSApplication) -> Bool {
        false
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
