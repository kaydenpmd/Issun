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
/// with the window titled by the pane shown (HIG, Settings). Each pane has the
/// Mac's columns: labels ending in a colon, lined up on the right of a column,
/// with their controls after them. Source is a form in that style. General and
/// Diagnostics are grids, because they have Calendar's separators (GroupSeparator).
/// A setting takes effect when it's changed, so there's no Apply button.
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

    var body: some View {
        Grid(alignment: .leadingFirstTextBaseline) {
            GridRow {
                emptyLabel
                Toggle("Open at login", isOn: $openAtLogin)
            }
            GridRow {
                emptyLabel
                // People decide whether the menu bar extra shows, in the app's
                // settings (HIG, "Menu bar extras").
                Toggle("Show in menu bar", isOn: $showInMenuBar)
            }
            GroupSeparator()
            GridRow {
                emptyLabel
                Toggle(isOn: $publicRead) {
                    VStack(alignment: .leading) {
                        Text("Public now playing")
                        Text("Lets a web page read what you’re playing from this Mac’s address without the key.")
                            .noteStyle()
                    }
                }
            }
            GridRow {
                Text("Port:")
                    .gridColumnAlignment(.trailing)
                VStack(alignment: .leading) {
                    // Room for five digits. No system value gives a number field's width.
                    TextField("Port", text: $port)
                        .labelsHidden()
                        .frame(width: 60)
                    Text("Where Issun listens on this Mac. Tailscale Funnel has to point at the same port.")
                        .noteStyle()
                }
            }
            GroupSeparator()
            GridRow {
                emptyLabel
                // The owner's words on Windows in Apple's capitals, which the owner
                // asked for on Dec 16, 2026, with an ellipsis because it opens
                // Issun's setup window (HIG, Buttons).
                Button("Set Up Again…") {}
            }
        }
    }

    /// A row's empty cell in the label column, as small as the column lets it be
    /// (Grid's documentation).
    private var emptyLabel: some View {
        Color.clear.gridCellUnsizedAxes([.horizontal, .vertical])
    }
}

/// The separator between groups of settings in Calendar 27.0's settings window
/// (run 49780658215): a line across the label and control columns both, 36
/// points from each side of the window, with 18 to 20 points between it and the
/// pop-up buttons around it. A columns-style form has no such line, so the panes
/// with one are grids, where a view outside a GridRow spans every column. The
/// pane's content starts 20 points in, and the grid adds its own spacing above
/// and below. No system value gives either distance.
private struct GroupSeparator: View {
    var body: some View {
        Divider()
            .padding(.horizontal, 16)
            .padding(.vertical, 10)
    }
}

/// Windows' "Connect your relay" section.
struct SourcePane: View {
    @State private var endpoint = Demo.endpoint
    @State private var qrShown = false
    @State private var keyShown = false

    var body: some View {
        Form {
            // The owner's heading on Windows. Apple's settings windows have no
            // heading inside a pane to copy, so it keeps sentence-style capitals.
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
                            // The owner's words on Windows in Apple's capitals.
                            // It makes the key at once, as on Windows, so it has
                            // no ellipsis (HIG, Buttons).
                            Button("New Key") {}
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
        Grid(alignment: .leadingFirstTextBaseline) {
            GridRow {
                Text("The source’s last report:")
                    .gridColumnAlignment(.trailing)
                Text(Demo.diag).reportStyle()
            }
            GroupSeparator()
            GridRow {
                Text("Check-in history:")
                VStack(alignment: .leading) {
                    Text(Demo.uptime).reportStyle()
                    Button("Refresh History") {}
                }
            }
            GroupSeparator()
            GridRow {
                Text("Log:")
                HStack {
                    Button("Open Log…") {}
                    Button("Show in Finder…") {}
                }
            }
        }
    }
}

private extension Text {
    /// A note under a setting: small secondary text, as Calendar's note under its
    /// Start week on pop-up button is.
    func noteStyle() -> some View {
        font(.subheadline)
            .foregroundStyle(.secondary)
            // So the text wraps instead of being cut off.
            .fixedSize(horizontal: false, vertical: true)
    }

    /// The phone's report and the check-in history: small monospaced text that
    /// people can select and copy.
    func reportStyle() -> some View {
        font(.subheadline.monospaced())
            .textSelection(.enabled)
            // So the text wraps instead of being cut off.
            .fixedSize(horizontal: false, vertical: true)
    }
}
