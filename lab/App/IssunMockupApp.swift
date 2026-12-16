import AppKit
import SwiftUI

/// A mockup of Issun on the Mac, for pictures: a menu bar extra where Windows has
/// its tray icon, and a settings window with the Windows window's sections in a
/// grouped form, as System Settings lays out its panes. Nothing is received or
/// sent. Demo has what it shows.
@main
struct IssunMockupApp: App {
    @State private var openAtLogin = true

    init() {
        NSLog("[mockup] launched, arguments: %@", ProcessInfo.processInfo.arguments.joined(separator: " "))
    }

    var body: some Scene {
        // Issun's picture as a template image (Assets), so macOS tints it, and a
        // menu rather than a popover, as the HIG's "Menu bar extras" asks.
        MenuBarExtra("Issun", image: "MenuBarIcon") {
            IssunMenu(openAtLogin: $openAtLogin)
        }
        .menuBarExtraStyle(.menu)

        // One pane, so the window is titled "Issun Settings" (HIG, Settings).
        Settings {
            SettingsView(openAtLogin: $openAtLogin)
        }
    }
}

/// Windows' tray menu (TrayIcon.cs) in the Mac's words: Settings… for Open
/// Issun, Open at Login for Start with Windows, and About Issun for the window's
/// About section. MenuBarExtra has no tooltip, so the tooltip's line about what's
/// playing heads the menu.
struct IssunMenu: View {
    @Binding var openAtLogin: Bool
    @Environment(\.openSettings) private var openSettings

    var body: some View {
        Text("\(Demo.title) · \(Demo.artist)")
        Divider()
        Button("Settings…") {
            NSLog("[mockup] menu: Settings…")
            NSApp.activate()
            openSettings()
        }
        .keyboardShortcut(",")
        Toggle("Open at Login", isOn: $openAtLogin)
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

/// Windows' window (MainView.xaml) top to bottom, in a grouped form. Its About
/// section is the menu's About Issun here. It has no Apply button, because a
/// setting on the Mac takes effect when it's changed.
struct SettingsView: View {
    @Binding var openAtLogin: Bool
    @State private var publicRead = false
    @State private var port = "8787"
    @State private var endpoint = Demo.endpoint
    @State private var qrShown = false
    @State private var keyShown = false
    @State private var diagnosticsExpanded = Demo.expandAll
    @State private var logExpanded = Demo.expandAll

    var body: some View {
        Form {
            Section("Now Playing") {
                NowPlayingRow()
            }

            Section("Status") {
                LabeledContent("Source", value: "Checking in, last push 3s ago")
                LabeledContent("Discord", value: "Connected as demo-user")
                LabeledContent("Receiver", value: "Listening on port 8787")
                LabeledContent {
                    Button("Refresh") {}
                } label: {
                    Text("Tailscale")
                    Text("Funnel is on for port 8787")
                }
            }

            // The owner's heading on Windows, kept word for word.
            Section("Connect your relay") {
                VStack(alignment: .leading) {
                    HStack {
                        Text("QR code")
                        Spacer()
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
                }
                LabeledContent("Endpoint") {
                    HStack {
                        TextField("Endpoint", text: $endpoint)
                            .labelsHidden()
                        Button("Copy") {}
                    }
                }
                LabeledContent {
                    HStack {
                        Button(keyShown ? "Hide" : "Show") { keyShown.toggle() }
                        Button("Copy") {}
                        // The owner's words on Windows, kept.
                        Button("New key") {}
                    }
                } label: {
                    Text("Key")
                    // The Mac's own mask for a secret, a bullet a character.
                    Text(keyShown ? Demo.key : String(repeating: "•", count: Demo.key.count))
                        .monospaced()
                }
                LabeledContent("Source") {
                    HStack {
                        Text("Connected")
                        Image(systemName: "checkmark.circle.fill")
                            .foregroundStyle(.green)
                    }
                }
            }

            Section {
                Toggle(isOn: $publicRead) {
                    Text("Public now playing")
                    Text("Lets a web page read what you’re playing from this Mac’s address without the key.")
                }
                LabeledContent {
                    // Room for five digits. No system value gives a number field's width.
                    TextField("Port", text: $port)
                        .labelsHidden()
                        .frame(width: 60)
                } label: {
                    Text("Port")
                    Text("Where Issun listens on this Mac. Tailscale Funnel has to point at the same port.")
                }
                Toggle("Open at login", isOn: $openAtLogin)
            } header: {
                Text("General")
            } footer: {
                HStack {
                    Spacer()
                    // The owner's words on Windows, kept.
                    Button("Set up again") {}
                }
            }

            Section {
                DisclosureGroup("Diagnostics", isExpanded: $diagnosticsExpanded) {
                    VStack(alignment: .leading) {
                        Text("The source’s last report")
                            .font(.headline)
                        Text(Demo.diag)
                            .font(.subheadline.monospaced())
                            .textSelection(.enabled)
                    }
                    VStack(alignment: .leading) {
                        Text("Check-in history")
                            .font(.headline)
                        Text(Demo.uptime)
                            .font(.subheadline.monospaced())
                            .textSelection(.enabled)
                    }
                    HStack {
                        Button("Refresh History") {}
                        Button("Show in Finder") {}
                    }
                }
                DisclosureGroup("Log", isExpanded: $logExpanded) {
                    // 320 points tall, Windows Issun's log box.
                    ScrollView {
                        Text(Demo.log)
                            .font(.subheadline.monospaced())
                            .textSelection(.enabled)
                            .frame(maxWidth: .infinity, alignment: .leading)
                    }
                    .frame(height: 320)
                    Button("Copy Log") {}
                }
            }
        }
        .formStyle(.grouped)
        // System Settings' detail column, 508 points wide and 573 tall under its
        // 52 point band, measured on macOS 27 (design library,
        // apple/macos-pages-for-artifacts). No system value gives a window's size.
        .frame(width: 508, height: 573)
        .onAppear {
            NSLog("[mockup] settings window opened, expanded: %@", Demo.expandAll ? "yes" : "no")
        }
    }
}

/// Windows' media card as a System Settings row: the cover at the row's start,
/// where the About pane's macOS row has its icon, then the title over the artist.
struct NowPlayingRow: View {
    @Environment(\.displayScale) private var displayScale
    private let corner = RoundedRectangle(cornerRadius: 4, style: .continuous)

    var body: some View {
        HStack {
            // 32 points, the size of the About pane's icon in its macOS row on macOS 27
            // (design library, apple/macos-pages-for-artifacts). Fitted, not cropped,
            // with the owner's hairline in the separator color, one pixel wide. The
            // corner isn't measured on the Mac: 4 is Windows Issun's.
            Image(nsImage: Demo.cover)
                .resizable()
                .aspectRatio(contentMode: .fit)
                .clipShape(corner)
                .overlay(corner.strokeBorder(Color(nsColor: .separatorColor), lineWidth: 1 / displayScale))
                .frame(width: 32, height: 32)
            VStack(alignment: .leading) {
                // The explicit E as Ammy draws it: a space, then e.square.fill at
                // small scale, in the title's color.
                Text("\(Demo.title) \(Image(systemName: "e.square.fill"))")
                    .imageScale(.small)
                    .lineLimit(1)
                Text(Demo.artist)
                    .font(.subheadline)
                    .foregroundStyle(.secondary)
                    .lineLimit(1)
            }
        }
        .accessibilityElement(children: .combine)
    }
}
