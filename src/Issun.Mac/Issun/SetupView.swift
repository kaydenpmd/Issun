import SwiftUI

/// Setting up Issun, which opens by itself the first time Issun runs, as Windows'
/// setup window does, and again from Set Up Again… in Settings (AppDelegate.showSetup).
/// Windows' setup has a page for each step. Here the steps are the sections of one
/// grouped form, as System Settings lays out its panes, and each takes effect as
/// it's changed, so Done only closes the window.
struct SetupView: View {
    let receiver: Receiver
    let loginItem: LoginItem
    let done: @MainActor () -> Void

    var body: some View {
        Form {
            // Windows' heading for its first page.
            Section("Make this Mac reachable with a Tailscale Funnel") {
                if let snapshot = receiver.snapshot {
                    TailscaleControls(receiver: receiver, tailscale: snapshot.tailscale, port: snapshot.server.port)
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
                        done()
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
    }
}
