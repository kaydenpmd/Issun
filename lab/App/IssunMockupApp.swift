import AppKit
import SwiftUI

/// A mockup of Issun on the Mac, for pictures, laid out the way Mac apps lay out
/// the same things (the owner's rule of Dec 16, 2026). Windows' tray icon and its
/// window's Status section are a menu bar extra here, whose menu shows what's
/// playing and the status. Windows' one long page is a settings window with a
/// pane for each group of settings. Nothing is received or sent. Demo has what it
/// shows.
@main
struct IssunMockupApp: App {
    @State private var showInMenuBar = true

    init() {
        NSLog("[mockup] launched, arguments: %@", ProcessInfo.processInfo.arguments.joined(separator: " "))
    }

    var body: some Scene {
        // Issun's picture as a template image (Assets), so macOS tints it, and a
        // menu rather than a popover, as the HIG's "Menu bar extras" asks.
        MenuBarExtra("Issun", image: "MenuBarIcon", isInserted: $showInMenuBar) {
            IssunMenu()
        }
        .menuBarExtraStyle(.menu)

        Settings {
            SettingsView(showInMenuBar: $showInMenuBar)
        }
    }
}

/// The menu. What's playing comes first, as Windows' tray tooltip has it. The
/// four lines of Windows' Status section follow, each a label and its state, as
/// the Mac's Wi-Fi and Bluetooth menu bar extras once showed "Wi-Fi: On" above
/// their commands. Menu items are title-style (HIG, Menus), so the states are
/// too. Settings… opens the window, where Windows' tray menu has Open Issun.
struct IssunMenu: View {
    @Environment(\.openSettings) private var openSettings

    var body: some View {
        Text("\(Demo.title) · \(Demo.artist)")
        Divider()
        Text("Source: Checking In")
        Text("Discord: Connected as \(Demo.discordUser)")
        Text("Receiver: Listening on Port \(Demo.port)")
        Text("Tailscale: Funnel Is On for Port \(Demo.port)")
        Divider()
        Button("Settings…") {
            NSLog("[mockup] menu: Settings…")
            // An app with no Dock icon comes forward first, or its window opens behind.
            NSApp.activate()
            openSettings()
        }
        .keyboardShortcut(",")
        Divider()
        Button("About Issun") {
            NSLog("[mockup] menu: About Issun")
            NSApp.activate()
            NSApp.orderFrontStandardAboutPanel(nil)
        }
        Button("Quit Issun") {
            NSLog("[mockup] menu: Quit Issun")
            NSApp.terminate(nil)
        }
        .keyboardShortcut("q")
    }
}

/// A pane for each group of Issun's settings, chosen from the window's toolbar,
/// with the window titled by the pane shown (HIG, Settings). Each pane is a form
/// in the Mac's default style: labels ending in a colon, lined up on the right of
/// a column, with their controls after them. A setting takes effect when it's
/// changed, so there's no Apply button.
struct SettingsView: View {
    @Binding var showInMenuBar: Bool
    // The HIG asks that the window open on the pane people used last.
    @AppStorage("settingsPane") private var pane = "general"

    var body: some View {
        TabView(selection: $pane) {
            Tab("General", systemImage: "gearshape", value: "general") {
                GeneralPane(showInMenuBar: $showInMenuBar)
            }
            Tab("Source", systemImage: "antenna.radiowaves.left.and.right", value: "source") {
                SourcePane()
            }
            Tab("Diagnostics", systemImage: "stethoscope", value: "diagnostics") {
                DiagnosticsPane()
            }
        }
        .scenePadding()
        // No system value gives a settings pane's width. 500 is a judgment.
        // Calendar's settings window on macOS 27 is 629 points wide, and its
        // labels are longer than Issun's (run 49772134193).
        .frame(width: 500)
        .onAppear { NSLog("[mockup] settings window opened on %@", pane) }
        .onChange(of: pane) { NSLog("[mockup] settings pane: %@", pane) }
    }
}

/// Windows' Settings section, with Start with Windows as Open at login.
struct GeneralPane: View {
    @Binding var showInMenuBar: Bool
    @State private var openAtLogin = true
    @State private var publicRead = false
    @State private var port = Demo.port

    // Calendar's settings window on macOS 27 has a separator between groups of
    // settings, and the columns form shows nothing between sections, so each group
    // here and in DiagnosticsPane ends with a Divider (run 49772134193). The form
    // puts a Divider in the controls column only, where Calendar's separators run
    // the width of the window (run 49774634306).
    var body: some View {
        Form {
            Toggle("Open at login", isOn: $openAtLogin)
            // People decide whether the menu bar extra shows, in the app's
            // settings (HIG, "Menu bar extras").
            Toggle("Show in menu bar", isOn: $showInMenuBar)
            Divider()
            Toggle(isOn: $publicRead) {
                Text("Public now playing")
                // Without this the description stops at one line, cut off.
                Text("Lets a web page read what you’re playing from this Mac’s address without the key.")
                    .fixedSize(horizontal: false, vertical: true)
            }
            LabeledContent("Port:") {
                VStack(alignment: .leading) {
                    // Room for five digits. No system value gives a number field's width.
                    TextField("Port", text: $port)
                        .labelsHidden()
                        .frame(width: 60)
                    Text("Where Issun listens on this Mac. Tailscale Funnel has to point at the same port.")
                        .font(.subheadline)
                        .foregroundStyle(.secondary)
                        .fixedSize(horizontal: false, vertical: true)
                }
            }
            Divider()
            // The owner's words on Windows, kept. It opens Issun's setup again.
            Button("Set up again") {}
        }
    }
}

/// Windows' "Connect your relay" section.
struct SourcePane: View {
    @State private var endpoint = Demo.endpoint
    @State private var qrShown = false
    @State private var keyShown = false

    var body: some View {
        Form {
            // The owner's heading on Windows, kept word for word.
            Section("Connect your relay") {
                // The label lines up with the first line of text beside it, so the
                // button comes first and the code goes on its own row under it.
                LabeledContent("QR code:") {
                    Button(qrShown ? "Hide" : "Show") { qrShown.toggle() }
                }
                // Blurred until Show, as on Windows, so a screenshot doesn't give
                // the key away. 200 points and a blur of 8 are Windows Issun's.
                Image(nsImage: Demo.qrCode)
                    .interpolation(.none)
                    .resizable()
                    .frame(width: 200, height: 200)
                    .blur(radius: qrShown ? 0 : 8)
                    .accessibilityLabel("QR code with the endpoint and key")
                LabeledContent("Endpoint:") {
                    HStack {
                        TextField("Endpoint", text: $endpoint)
                            .labelsHidden()
                        Button("Copy") {}
                    }
                }
                LabeledContent("Key:") {
                    VStack(alignment: .leading) {
                        // The Mac's own mask for a secret, a bullet a character.
                        Text(keyShown ? Demo.key : String(repeating: "•", count: Demo.key.count))
                            .monospaced()
                        HStack {
                            Button(keyShown ? "Hide" : "Show") { keyShown.toggle() }
                            Button("Copy") {}
                            // The owner's words on Windows, kept.
                            Button("New key") {}
                        }
                    }
                }
                LabeledContent("Status:") {
                    Label {
                        Text("Connected")
                    } icon: {
                        Image(systemName: "checkmark.circle.fill")
                            .foregroundStyle(.green)
                    }
                }
            }
        }
    }
}

/// Windows' Diagnostics and Log sections. The Mac opens a log file in Console,
/// so the log has a button where Windows has a box.
struct DiagnosticsPane: View {
    var body: some View {
        Form {
            LabeledContent("The source’s last report:") {
                Text(Demo.diag).reportStyle()
            }
            Divider()
            LabeledContent("Check-in history:") {
                VStack(alignment: .leading) {
                    Text(Demo.uptime).reportStyle()
                    Button("Refresh History") {}
                }
            }
            Divider()
            LabeledContent("Log:") {
                HStack {
                    Button("Open Log…") {}
                    Button("Show in Finder…") {}
                }
            }
        }
    }
}

private extension Text {
    /// The phone's report and the check-in history: small monospaced text that
    /// people can select and copy.
    func reportStyle() -> some View {
        font(.subheadline.monospaced())
            .textSelection(.enabled)
            // Without this the form cuts the text off after its first lines.
            .fixedSize(horizontal: false, vertical: true)
    }
}
