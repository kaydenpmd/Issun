import AppKit
import SwiftUI

/// Setting up Issun, which opens by itself the first time Issun runs, as Windows'
/// setup window does, and again from Set Up Again… in Settings. Windows' setup has
/// a page for each step. Here the steps are the sections of one grouped form, as
/// System Settings lays out its panes, and each takes effect as it's changed, so
/// Done only closes the window.
struct SetupView: View {
    static let windowID = "setup"

    let receiver: Receiver
    let loginItem: LoginItem
    @Environment(\.dismissWindow) private var dismissWindow
    @AppStorage("setupShown") private var setupShown = false

    var body: some View {
        Form {
            // Windows' heading for its first page.
            Section("Make this Mac reachable with a Tailscale Funnel") {
                if let snapshot = receiver.snapshot {
                    TailscaleControls(receiver: receiver, snapshot: snapshot)
                } else {
                    Text(receiver.problem ?? "Starting…")
                }
            }
            Section("Connect your relay") {
                SourceRows(receiver: receiver, tag: "setup")
            }
            Section {
                OpenAtLoginToggle(receiver: receiver, loginItem: loginItem)
            } footer: {
                HStack {
                    Spacer()
                    Button("Done") {
                        receiver.log("[setup] Done")
                        dismissWindow(id: Self.windowID)
                    }
                    .keyboardShortcut(.defaultAction)
                }
            }
        }
        .formStyle(.grouped)
        // As wide as the settings window. No system value gives a window's size.
        // 640 points tall leaves room for every section on the smallest Mac
        // screens, 768 points tall.
        .frame(width: 500, height: 640)
        .onAppear {
            receiver.log("[setup] window opened\(setupShown ? "" : " for the first time")")
            setupShown = true
            // An app with no Dock icon comes forward first, or its window opens behind.
            NSApp.activate()
        }
        .onDisappear { receiver.log("[setup] window closed") }
    }
}
