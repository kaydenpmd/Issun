import Accessibility
import SwiftUI

/// Setting up Issun, which opens by itself the first time Issun runs, as Windows'
/// setup window does, and again from Set Up Again… in Settings (AppDelegate.showSetup).
/// It has a page for each step, with the buttons in sight at the window's foot, as
/// Issun has on Windows and Linux, and as Apple's assistants and most big Mac apps
/// have. The title, the description and the buttons are laid out as Migration
/// Assistant's (design library, apple/macos-menu-bar-apps), over System Settings'
/// grouped form. The Tailscale and relay pages take effect as they're used, and Open
/// at Login on Done.
struct SetupView: View {
    let receiver: Receiver
    let loginItem: LoginItem
    /// The setup that opens by itself, the only one that turns Open at login on by
    /// itself, as on Windows.
    let firstRun: Bool
    let done: @MainActor () -> Void
    @State private var page = SetupPage.tailscale
    // Kept here, so that Back doesn't lose what was typed on the relay page.
    @State private var typedEndpoint: String?
    /// Nil until the switch is used.
    @State private var pickedLogin: Bool?
    @State private var loginProblem: String?

    var body: some View {
        VStack(spacing: 0) {
            Form {
                Section {
                    switch page {
                    case .tailscale:
                        if let snapshot = receiver.snapshot {
                            TailscaleControls(receiver: receiver, tailscale: snapshot.tailscale, port: snapshot.server.port)
                        } else {
                            Text(receiver.problem ?? "Starting…")
                        }
                    case .relay:
                        SourceRows(receiver: receiver, grouped: true, typedEndpoint: $typedEndpoint)
                    case .login:
                        OpenAtLoginToggle(isOn: openAtLogin, problem: loginProblem)
                    }
                } header: {
                    // Migration Assistant's title and description are both 17
                    // points, which is title 2, with nothing between them.
                    VStack(alignment: .leading, spacing: 0) {
                        Text(page.title)
                            .font(.title2.bold())
                            .accessibilityAddTraits(.isHeader)
                        Text(page.explanation)
                            .font(.title2)
                            .foregroundStyle(.secondary)
                    }
                    .noteWraps()
                    // The rows start at one height on every page, 87 points under the
                    // title's top, whether the description takes one line or two, as
                    // Migration Assistant's do. The form leaves 10 of them under a
                    // header. No system value gives the rest.
                    .frame(minHeight: 77, alignment: .top)
                }
            }
            .formStyle(.grouped)

            // Migration Assistant's buttons are 128 points wide and 16 apart, 20
            // from the window's edges. No system value gives any of the three.
            HStack(spacing: 16) {
                Spacer()
                Group {
                    if let previous = page.previous {
                        Button {
                            show(previous, from: "Back")
                        } label: {
                            Text("Back").frame(maxWidth: .infinity)
                        }
                    }
                    Button(action: moveOn) {
                        Text(page.next == nil ? "Done" : "Continue").frame(maxWidth: .infinity)
                    }
                    .keyboardShortcut(.defaultAction)
                }
                .frame(width: 128)
            }
            .controlSize(.extraLarge)
            .padding([.horizontal, .bottom], 20)
        }
    }

    private var openAtLogin: Binding<Bool> {
        Binding { pickedLogin ?? (firstRun || loginItem.isOn) } set: { pickedLogin = $0 }
    }

    private func show(_ page: SetupPage, from button: String) {
        receiver.log("[setup] \(button), to the \(page) page")
        self.page = page
        // VoiceOver stays on the button, so it's told what came, as on Windows.
        AccessibilityNotification.Announcement(page.title).post()
    }

    /// Continue always moves on, as Next does on GNOME and KDE, and Done closes
    /// setup unless the system refuses the login item, which the page then says.
    private func moveOn() {
        if let next = page.next {
            show(next, from: "Continue")
            return
        }
        let wanted = openAtLogin.wrappedValue
        receiver.log("[setup] Done, with open at login \(wanted ? "on" : "off")")
        loginProblem = wanted == loginItem.isOn ? nil : loginItem.change(to: wanted, receiver: receiver)
        if loginProblem == nil {
            done()
        }
    }
}
