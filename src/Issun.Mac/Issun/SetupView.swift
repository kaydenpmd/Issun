import Accessibility
import SwiftUI

/// Setting up Issun, which opens by itself the first time Issun runs, as Windows'
/// setup window does, and again from Set Up Again… in Settings (AppDelegate.showSetup).
/// It has a page for each step, with the buttons in sight at the window's foot, as
/// Issun has on Windows and Linux, and as Apple's assistants and most big Mac apps
/// have. The title, the description and the buttons are laid out as Migration
/// Assistant's (design library, apple/macos-menu-bar-apps), over System Settings'
/// grouped form. The Tailscale and relay pages take effect as they're used, and Open
/// at Login on Continue. Either answer on the last page closes setup. Closing the
/// window there answers nothing, so nothing is shared.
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
    @State private var analyticsProblem: String?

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
                    case .analytics:
                        if let analyticsProblem {
                            Text(analyticsProblem)
                        }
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

            // Migration Assistant's buttons are 16 points apart, 20 from the window's
            // edges. No system value gives either.
            HStack(spacing: 16) {
                Spacer()
                if let previous = page.previous {
                    footButton("Back") { show(previous, from: "Back") }
                }
                if page == .analytics {
                    // The answers are the buttons, as on Ammy's page and on the Mac's
                    // own "Improve Assistive Voice Features", with the same words.
                    // Neither is the default button, so Return never answers, and
                    // Don't Share is where Continue was.
                    Button("Share with Kayden") { answer(true) }
                    footButton("Don’t Share") { answer(false) }
                } else {
                    footButton("Continue", action: moveOn)
                        .keyboardShortcut(.defaultAction)
                }
            }
            .controlSize(.extraLarge)
            .padding([.horizontal, .bottom], 20)
        }
    }

    /// As wide as Migration Assistant's, 128 points. No system value gives it.
    private func footButton(_ label: String, action: @escaping () -> Void) -> some View {
        Button(action: action) {
            Text(label).frame(maxWidth: .infinity)
        }
        .frame(width: 128)
    }

    private var openAtLogin: Binding<Bool> {
        Binding { pickedLogin ?? (firstRun || loginItem.isOn) } set: { pickedLogin = $0 }
    }

    private func show(_ page: SetupPage, from button: String) {
        receiver.log("[setup] \(button, privacy: .public), to the \(page) page")
        self.page = page
        // VoiceOver stays on the button, so it's told what came, as on Windows.
        AccessibilityNotification.Announcement(page.title).post()
    }

    /// Continue moves on, as Next does on GNOME and KDE, unless the system refuses
    /// the login item, which the page then says.
    private func moveOn() {
        if page == .login {
            let wanted = openAtLogin.wrappedValue
            receiver.log("[setup] Continue, with open at login \(wanted ? "on" : "off", privacy: .public)")
            loginProblem = wanted == loginItem.isOn ? nil : loginItem.change(to: wanted, receiver: receiver)
            guard loginProblem == nil else { return }
        }
        if let next = page.next {
            show(next, from: "Continue")
        }
    }

    /// Closes setup unless the answer couldn't be saved, which the page then says.
    private func answer(_ share: Bool) {
        receiver.log("[setup] \(share ? "Share with Kayden" : "Don't Share", privacy: .public)")
        Task {
            analyticsProblem = await receiver.shareLog(share)
            if analyticsProblem == nil {
                done()
            }
        }
    }
}
