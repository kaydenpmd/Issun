import AppKit
import SwiftUI

/// The menu. What's playing comes first, as Windows' tray tooltip has it. A line
/// for each problem follows while there is one, as the General pane shows them
/// (the owner, Dec 16, 2026: "i only want these things to show up as a banner if
/// there's an error"), each a label and its state, as the Mac's Wi-Fi and Bluetooth
/// menu bar extras once showed "Wi-Fi: On" above their commands. Menu items are
/// title-style (HIG, Menus), so the states are too, and the General pane has them
/// as sentences, with what to do. Settings… opens the window, where Windows' tray
/// menu has Open Issun.
struct IssunMenu: View {
    let receiver: Receiver
    @Environment(\.openSettings) private var openSettings

    var body: some View {
        if let snapshot = receiver.snapshot {
            Text(MenuText.nowPlaying(snapshot))
            let problems = receiver.problems
            if problems.any {
                Divider()
                if problems.discord != nil {
                    Text("Discord: \(MenuText.discord(snapshot.discord))")
                }
                if problems.receiver != nil {
                    Text("Receiver: \(MenuText.receiver(snapshot.server))")
                }
                if problems.tailscale != nil {
                    Text("Tailscale: \(MenuText.tailscale(snapshot.tailscale, port: snapshot.server.port))")
                }
            }
        } else {
            Text(receiver.problem ?? "Starting…")
        }
        Divider()
        Button("Settings…") {
            receiver.log("[ui] menu: Settings…")
            // An app with no Dock icon comes forward first, or its window opens behind.
            NSApp.activate()
            openSettings()
        }
        .keyboardShortcut(",")
        Divider()
        Button("About Issun") {
            receiver.log("[ui] menu: About Issun")
            NSApp.activate()
            NSApp.orderFrontStandardAboutPanel(nil)
        }
        Button("Quit Issun") {
            receiver.log("[ui] menu: Quit Issun")
            NSApp.terminate(nil)
        }
        .keyboardShortcut("q")
    }
}
