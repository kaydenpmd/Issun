import AppKit
import SwiftUI

/// A pane for each group of Issun's settings, chosen from the window's toolbar,
/// with the window titled by the pane shown (HIG, Settings). Each pane has the
/// Mac's columns: labels ending in a colon, lined up on the right of a column,
/// with their controls after them. Source is a form in that style, under its
/// heading. The others are grids, because they have Calendar's separators
/// (GroupSeparator). A setting takes effect when it's changed, so there's no Apply
/// button. Since Dec 16, 2026, there's no Status pane: what's wrong shows at the top
/// of General, only while it's wrong.
struct SettingsView: View {
    /// As wide as Calendar's settings window on macOS 27 (run 49780658215), which
    /// leaves room for Tailscale's address in the Source pane. No system value gives
    /// the width.
    static let width: CGFloat = 629

    let receiver: Receiver
    let loginItem: LoginItem
    @Binding var showInMenuBar: Bool
    let openSetup: @MainActor () -> Void
    // The HIG asks that the window open on the pane people used last.
    @AppStorage("settingsPane") private var pane = SettingsPane.general
    @State private var typedEndpoint: String?

    var body: some View {
        TabView(selection: $pane) {
            Tab("General", systemImage: "gearshape", value: SettingsPane.general) {
                GeneralPane(receiver: receiver, loginItem: loginItem, showInMenuBar: $showInMenuBar, openSetup: openSetup)
            }
            Tab("Source", systemImage: "antenna.radiowaves.left.and.right", value: SettingsPane.source) {
                // The owner's heading on Windows, as setup has it. Calendar's and
                // Terminal's panes have none, so its place, its bold and its capitals
                // are those of System Settings' headings, over the group at its leading
                // edge, with the 10 points a grouped form leaves between them. No system
                // value gives the 10. As the form's own section heading, it was in the
                // column of values.
                VStack(alignment: .leading, spacing: 10) {
                    Text(SetupPage.relay.title)
                        .font(.headline)
                        .accessibilityAddTraits(.isHeader)
                    Form {
                        SourceRows(receiver: receiver, grouped: false, typedEndpoint: $typedEndpoint)
                    }
                }
            }
            Tab("Diagnostics", systemImage: "stethoscope", value: SettingsPane.diagnostics) {
                DiagnosticsPane(receiver: receiver)
            }
        }
        .scenePadding(.vertical)
        // Calendar 27.0 keeps a pane's content and its separators 36 points from
        // each side of the window, and only its Help button 19 (run 49780658215).
        // No system value gives the 36.
        .padding(.horizontal, 36)
        .frame(width: Self.width)
        .onAppear { receiver.log("[ui] settings window opened on \(pane)") }
        .onChange(of: pane) { receiver.log("[ui] settings pane: \(pane)") }
    }
}

/// Windows' Settings section, with Start with Windows as Open at login, under
/// what's wrong.
struct GeneralPane: View {
    let receiver: Receiver
    let loginItem: LoginItem
    @Binding var showInMenuBar: Bool
    let openSetup: @MainActor () -> Void
    @State private var loginProblem: String?

    var body: some View {
        Grid(alignment: .leadingFirstTextBaseline, verticalSpacing: settingsRowSpacing) {
            // What's wrong, only while it's wrong, as Windows shows an InfoBar at
            // the top of its window for each (the owner, Dec 16, 2026: "i only want
            // these things to show up as a banner if there's an error"). The Mac
            // has no InfoBar, and Apple's settings windows show a problem as words
            // with the button that fixes it, as Privacy & Security shows a blocked
            // app with Open Anyway (design library, apple/settings-action-rows). So
            // each is a row of this pane, labeled as the Status pane labeled them,
            // first, in the pane the window opens on until people choose another.
            let problems = receiver.problems
            if let discord = problems.discord {
                settingsRow("Discord:") {
                    Text(discord).problemStyle()
                }
            }
            if let reason = problems.receiver {
                settingsRow("Receiver:") {
                    Text(reason).problemStyle()
                }
            }
            if problems.any {
                GroupSeparator()
            }
            settingsRow {
                OpenAtLoginToggle(isOn: openAtLogin, problem: loginProblem)
            }
            settingsRow {
                // People decide whether the menu bar extra shows, in the app's
                // settings (HIG, "Menu bar extras").
                Toggle("Show in menu bar", isOn: $showInMenuBar)
            }
            GroupSeparator()
            settingsRow {
                Toggle(isOn: publicRead) {
                    // Windows' second line, which Windows marks with a warning icon
                    // while the switch is on. The design library has no macOS settings
                    // row with a warning mark, so the line is a note alone.
                    VStack(alignment: .leading) {
                        Text("Public now playing")
                        Text("Lets a web page read what you’re playing from this Mac’s address without the key.")
                            .noteStyle()
                        Text("Anyone who has the address can then see what you’re listening to.")
                            .noteStyle()
                    }
                }
            }
            GroupSeparator()
            settingsRow {
                // The owner's words on Windows in Apple's capitals, which the owner
                // asked for on Dec 16, 2026, with an ellipsis because it opens
                // Issun's setup window (HIG, Buttons).
                Button("Set Up Again…") {
                    receiver.log("[ui] settings: Set Up Again…")
                    openSetup()
                }
            }
            GroupSeparator()
            settingsRow {
                // Windows has it under the version, in About, where the owner asked
                // for it (Dec 23, 2026). The Mac shows the version only in the
                // standard About window, which holds no controls, so it's last here.
                ShareLogToggle(receiver: receiver)
            }
        }
        .onChange(of: showInMenuBar) { receiver.log("[ui] settings: show in menu bar \(showInMenuBar ? "on" : "off", privacy: .public)") }
    }

    private var openAtLogin: Binding<Bool> {
        Binding { loginItem.isOn } set: { loginProblem = loginItem.change(to: $0, receiver: receiver) }
    }

    private var publicRead: Binding<Bool> {
        Binding {
            receiver.settings?.publicRead ?? false
        } set: { on in
            Task { await receiver.change("publicRead", "public now playing", to: on) }
        }
    }
}

/// Open at login, in the General pane and on setup's page for it, over why the
/// system refused it.
struct OpenAtLoginToggle: View {
    @Binding var isOn: Bool
    let problem: String?

    var body: some View {
        VStack(alignment: .leading) {
            Toggle("Open at login", isOn: $isOn)
            if let problem {
                Text(problem).noteStyle()
            }
        }
    }
}

/// Share App Analytics, in the General pane: the iPhone's name for Ammy's switch, in
/// its page of the Settings app. It's off until somebody answers yes, because nothing
/// is shared before that.
struct ShareLogToggle: View {
    let receiver: Receiver
    @State private var problem: String?

    var body: some View {
        VStack(alignment: .leading) {
            Toggle(isOn: sharesLog) {
                VStack(alignment: .leading) {
                    Text("Share App Analytics")
                    Text("Help Kayden improve Issun by sharing app activity and errors with him.")
                        .noteStyle()
                    Text("Names, songs, addresses, and file locations are never shared.")
                        .noteStyle()
                }
            }
            if let problem {
                Text(problem).noteStyle()
            }
        }
    }

    private var sharesLog: Binding<Bool> {
        Binding {
            receiver.settings?.shareLog ?? false
        } set: { on in
            Task { problem = await receiver.shareLog(on) }
        }
    }
}

/// Tailscale's state as a sentence, and what to do about it: Download Tailscale
/// when it isn't installed, Turn On Funnel whenever Funnel isn't reaching Issun,
/// as Windows offers it, and Check Again. What Tailscale answers shows under them.
/// In the setup window.
struct TailscaleControls: View {
    let receiver: Receiver
    // Only what the row shows, so a check-in that changes neither leaves the
    // row as it was.
    let tailscale: Snapshot.Tailscale?
    let port: Int
    @Environment(\.openURL) private var openURL
    @State private var output: String?
    @State private var busy = false

    var body: some View {
        VStack(alignment: .leading) {
            Text(StatusText.tailscale(tailscale, port: port)).problemStyle()
            HStack {
                if tailscale?.installed == false {
                    Button("Download Tailscale") {
                        receiver.log("[ui] Download Tailscale")
                        // Tailscale's page for the Mac, which has both its versions.
                        openURL(URL(string: "https://tailscale.com/download/mac")!)
                    }
                }
                if StatusText.offerFunnel(tailscale) {
                    Button("Turn On Funnel", action: turnOnFunnel)
                }
                Button("Check Again", action: checkAgain)
            }
            .disabled(busy)
            if let output {
                Text(output).reportStyle()
            }
        }
    }

    private func turnOnFunnel() {
        receiver.log("[ui] Turn On Funnel")
        busy = true
        output = nil
        Task {
            let reply = await receiver.request("enableFunnel")
            let text = reply.output?.trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
            // Windows' words when Tailscale says nothing.
            output = !text.isEmpty ? text : reply.ok ? "Funnel is on." : reply.error ?? "Tailscale didn’t say why."
            if reply.ok {
                await receiver.request("refreshTailscale")
            } else {
                receiver.log("[ui] Turn On Funnel didn't succeed: \(output?.split(separator: "\n").first ?? "")")
            }
            busy = false
        }
    }

    private func checkAgain() {
        receiver.log("[ui] Check Again")
        busy = true
        output = nil
        Task {
            let reply = await receiver.request("refreshTailscale")
            if !reply.ok {
                output = "Issun couldn’t check Tailscale. \(reply.error ?? "")"
            }
            busy = false
        }
    }
}

/// Windows' "Connect your relay": whether a source is checking in, the QR code,
/// the endpoint, the key and the port. The Source pane and the setup window show
/// the same rows, as Windows' setup page and main window do (the owner, Nov 12, 2026).
///
/// The endpoint field follows the endpoint Issun knows, Tailscale's, until it's
/// edited, and the QR code follows what's typed. As on Windows, nothing typed is
/// saved: the field is only for the code. The window around the rows keeps what's
/// typed while it's open.
struct SourceRows: View {
    let receiver: Receiver
    /// True in setup, where the rows are grouped and have no colon after a label and
    /// their controls at the right, as System Settings' rows do. False in the settings
    /// window, where they're in columns.
    let grouped: Bool
    /// Nil until the field is edited.
    @Binding var typedEndpoint: String?
    @Environment(\.colorScheme) private var colorScheme
    @State private var qrShown = false
    @State private var keyShown = false
    @State private var keyProblem: String?
    @State private var qrImage: NSImage?

    var body: some View {
        let key = receiver.settings?.key ?? ""
        let address = PairingCode.address(endpoint.wrappedValue)
        // A field that can't be an address leaves the code on Issun's own endpoint, dimmed.
        let stale = address == nil
        let code = PairingCode.payload(endpoint: codeEndpoint(address), key: key)

        // First since Dec 16, 2026, as on Windows (the owner: "move the "source"
        // card to the top of the section, and rename said card to "status."").
        LabeledContent(label("Status")) {
            // Until a source checks in, Windows shows a progress ring and the
            // owner's "Waiting...", then "Connected" (Nov 12, 2026), with no
            // mark since Dec 17, 2026 (the owner: "remove the checkmark from
            // the "status" card").
            if let s = receiver.snapshot, s.lastCheckinAt > 0, !s.phoneSilent {
                Text("Connected")
            } else {
                HStack {
                    ProgressView().controlSize(.small)
                    Text("Waiting…")
                }
            }
        }
        // The label lines up with the first line of text beside it, so the
        // button comes first and the code goes on its own row under it.
        LabeledContent(label("QR code")) {
            Button(qrShown ? "Hide" : "Show") {
                qrShown.toggle()
                receiver.log("[ui] \(tag, privacy: .public): QR code \(qrShown ? "shown" : "hidden", privacy: .public)")
            }
        }
        // On a row that's always there, so the first code is drawn as the rows appear.
        .onChange(of: CodeKey(payload: code, dark: colorScheme == .dark), initial: true) { _, codeKey in
            qrImage = PairingCode.image(codeKey.payload, dark: codeKey.dark)
        }
        // Blurred until Show, as on Windows, so a screenshot doesn't give the key
        // away, and dimmed while the field can't be an address, as Windows dims
        // a code that's waiting for an edit. 200 points and the blurs and the
        // dimming are Windows Issun's (PairingViewModel.cs), from MetaMask. The
        // blur is opaque, so it stops at the code's edges instead of fading into
        // the window, which the owner asked for on Dec 16, 2026: "can you make
        // them hard?"
        if let qrImage {
            Image(nsImage: qrImage)
                .interpolation(.none)
                .resizable()
                .frame(width: 200, height: 200)
                .blur(radius: !qrShown ? 8 : stale ? 4 : 0, opaque: true)
                .opacity(stale ? 0.3 : 1)
                .accessibilityLabel("QR code with the endpoint and key")
        }
        LabeledContent(label("Endpoint")) {
            VStack(alignment: alignment) {
                HStack {
                    // An address longer than the field wraps, and the window makes room
                    // for it. Without noteWraps(), the field stayed one line tall and
                    // showed only the address's last line (run 51516950699).
                    TextField("Endpoint", text: endpoint, axis: .vertical)
                        .labelsHidden()
                        .noteWraps()
                    Button("Copy") {
                        copy(endpoint.wrappedValue.trimmingCharacters(in: .whitespacesAndNewlines), "endpoint")
                    }
                    .disabled(endpoint.wrappedValue.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty)
                }
                if stale {
                    // Windows' sentence (PairingViewModel.cs).
                    Text("Enter a valid endpoint, like https://example.com/now-playing.").noteStyle()
                }
            }
        }
        LabeledContent(label("Key")) {
            VStack(alignment: alignment) {
                // The Mac's own mask for a secret, a bullet a character.
                Text(keyShown ? key : String(repeating: "•", count: key.count))
                    .monospaced()
                HStack {
                    Button(keyShown ? "Hide" : "Show") {
                        keyShown.toggle()
                        receiver.log("[ui] \(tag, privacy: .public): key \(keyShown ? "shown" : "hidden", privacy: .public)")
                    }
                    Button("Copy") { copy(key, "key") }
                    // The owner's words on Windows in Apple's capitals. It makes
                    // the key at once, as on Windows, so it has no ellipsis (HIG, Buttons).
                    Button("New Key", action: newKey)
                }
                if let keyProblem {
                    Text(keyProblem).noteStyle()
                }
            }
        }
        // Where Issun listens on this Mac, chosen when its settings were made, and
        // changed only in the settings file (the owner, Dec 16, 2026: "add a
        // "port" card to this section under "key."", "make it editable in the
        // settings file only").
        LabeledContent(label("Port")) {
            Text(receiver.settings.map { String($0.port) } ?? "")
                .textSelection(.enabled)
        }
    }

    private struct CodeKey: Equatable {
        let payload: String
        let dark: Bool
    }

    /// The log lines' tag, the window the rows are in.
    private var tag: String { grouped ? "setup" : "settings" }

    private var alignment: HorizontalAlignment { grouped ? .trailing : .leading }

    private func label(_ name: String) -> String { grouped ? name : name + ":" }

    private var endpoint: Binding<String> {
        Binding {
            shownEndpoint
        } set: { edited in
            // A field that wraps takes line breaks, and no address has one.
            let text = edited.filter { !$0.isNewline }
            // The field writes back the text it shows when it takes the focus,
            // which isn't an edit. The setup window's field took the focus while
            // it was still empty, before the receiver's first report, and stayed
            // empty, with no endpoint in the QR code (run 49944562616).
            guard text != shownEndpoint else { return }
            if typedEndpoint == nil {
                receiver.log("[ui] \(tag, privacy: .public): endpoint edited")
            }
            typedEndpoint = text
        }
    }

    private var shownEndpoint: String {
        typedEndpoint ?? receiver.snapshot?.endpointUrl ?? ""
    }

    /// The endpoint the code holds: the field's as an address, none for a blank
    /// field, and Issun's own while the field can't be an address.
    private func codeEndpoint(_ address: String?) -> String? {
        switch address {
        case .none: receiver.snapshot?.endpointUrl
        case .some(""): nil
        case .some(let address): address + "/now-playing"
        }
    }

    private func copy(_ text: String, _ what: String) {
        NSPasteboard.general.clearContents()
        let copied = NSPasteboard.general.setString(text, forType: .string)
        receiver.log("[ui] \(tag, privacy: .public): \(copied ? "copied" : "couldn't copy", privacy: .public) the \(what, privacy: .public)")
    }

    private func newKey() {
        receiver.log("[ui] \(tag, privacy: .public): making a new key")
        keyProblem = nil
        Task {
            let reply = await receiver.request("newKey")
            if reply.ok {
                keyShown = true
            } else {
                keyProblem = "Issun couldn’t create a new key. \(reply.error ?? "")"
                receiver.log("[ui] \(tag, privacy: .public): couldn't make a new key: \(reply.error ?? "no reason given")")
            }
        }
    }
}

/// Windows' Diagnostics and Log sections. The Mac opens a log file in Console,
/// so the log has buttons where Windows has a box.
struct DiagnosticsPane: View {
    let receiver: Receiver
    @State private var history: String?

    var body: some View {
        Grid(alignment: .leadingFirstTextBaseline, verticalSpacing: settingsRowSpacing) {
            settingsRow("The source’s last report:") {
                // Windows' sentence (MainViewModel.Diagnostics.cs).
                Text(StatusText.present(receiver.snapshot?.diagSummary) ?? "The source hasn’t sent a report yet.")
                    .reportStyle()
            }
            GroupSeparator()
            settingsRow("Check-in history:") {
                VStack(alignment: .leading) {
                    // The history has a few lines for each build of the source, so
                    // it scrolls. No system value gives a text box's height; 160
                    // points shows about ten lines.
                    GroupBox {
                        ScrollView {
                            Text(history ?? "Loading…")
                                .reportStyle()
                                .frame(maxWidth: .infinity, alignment: .leading)
                        }
                        .frame(height: 160)
                    }
                    // The label sits beside the history's first line, as it did in
                    // the mockup. A scroll view passes no baseline out, so this is
                    // where the first line's baseline was, 16 points under the
                    // box's top (run 49915651048). No system value gives it.
                    .alignmentGuide(.firstTextBaseline) { $0[.top] + 16 }
                    Button("Refresh History") {
                        receiver.log("[ui] diagnostics: Refresh History")
                        Task { await loadHistory() }
                    }
                }
            }
            GroupSeparator()
            settingsRow("Log:") {
                HStack {
                    Button("Open Log") { log(open: true) }
                    Button("Show in Finder") { log(open: false) }
                }
                .disabled(receiver.hello?.logFile == nil)
            }
        }
        .task { await loadHistory() }
    }

    private func loadHistory() async {
        let reply = await receiver.request("uptimeSummary")
        history = reply.ok ? reply.text ?? "" : "Issun couldn’t read the history. \(reply.error ?? "")"
    }

    private func log(open: Bool) {
        guard let path = receiver.hello?.logFile else { return }
        let url = URL(filePath: path)
        receiver.log("[ui] diagnostics: \(open ? "Open Log" : "Show in Finder", privacy: .public)")
        if open {
            if !NSWorkspace.shared.open(url) {
                receiver.log("[ui] diagnostics: no app opened \(path)")
            }
        } else {
            NSWorkspace.shared.activateFileViewerSelecting([url])
        }
    }
}

/// The space between a settings grid's rows. Checkboxes in Calendar 27.0's
/// settings window and radio buttons in Terminal's sit 22 points apart, top to
/// top, as the checkboxes did in the columns-style form these panes were (runs
/// 49780658215 and 49781292508). A grid's own spacing put them 24 apart (run
/// 49786833696). A checkbox here is 16 points tall, so 6 between rows makes 22.
/// No system value gives a form's row spacing outside a form.
private let settingsRowSpacing: CGFloat = 6

/// A row of a settings grid: its label, lined up on the right of the label
/// column, and its controls. The controls column takes the rest of the pane's
/// width, as a columns-style form's does, so a GroupSeparator spans the pane.
@MainActor
private func settingsRow(_ label: LocalizedStringKey, @ViewBuilder controls: () -> some View) -> some View {
    GridRow {
        Text(label)
            .gridColumnAlignment(.trailing)
        controls()
            .frame(maxWidth: .infinity, alignment: .leading)
    }
}

/// A row of a settings grid with nothing in the label column. Its empty cell has
/// no size, so the label column is as wide as its labels. Grid's documentation
/// makes an empty cell from an unsized Color.clear, but the grid shares the pane's
/// width equally among the columns that contain a flexible view, and that left the
/// controls half the pane (run 49790565842). The row lines up its cells' tops,
/// because on the first text baseline, the Public now playing box sat 33 points
/// under the separator, where Calendar's checkbox sits 18 under its own (run
/// 49786833696).
@MainActor
private func settingsRow(@ViewBuilder controls: () -> some View) -> some View {
    GridRow(alignment: .top) {
        Color.clear
            .frame(width: 0, height: 0)
        controls()
            .frame(maxWidth: .infinity, alignment: .leading)
    }
}

/// The separator between groups of settings in Calendar 27.0's settings window
/// (run 49780658215): a line across the label and control columns both, as wide
/// as the pane's content (SettingsView). A columns-style form has no such line,
/// so the panes with one are grids, where a view outside a GridRow spans every
/// column. The line takes the rows' width, because sized by its own width it made
/// the label column 100 points wider (run 49786833696). With the grid's row
/// spacing, the padding leaves 15 points between a checkbox and the line under
/// it, and 17 between the line and a checkbox under it, as Calendar does. No
/// system value gives either.
private struct GroupSeparator: View {
    var body: some View {
        Divider()
            .padding(.top, 9)
            .padding(.bottom, 11)
            .gridCellUnsizedAxes(.horizontal)
    }
}

@MainActor
extension Text {
    /// A note under a setting: small secondary text, as Calendar's note under its
    /// Start week on pop-up button is.
    func noteStyle() -> some View {
        font(.subheadline)
            .foregroundStyle(.secondary)
            .noteWraps()
    }

    /// A problem's words, which people can select and copy, as Issun's error
    /// lines on Windows can.
    func problemStyle() -> some View {
        textSelection(.enabled)
            .noteWraps()
    }

    /// The source's report and the check-in history: small monospaced text that
    /// people can select and copy.
    func reportStyle() -> some View {
        font(.subheadline.monospaced())
            .textSelection(.enabled)
            .noteWraps()
    }
}

@MainActor
extension View {
    /// So a long line wraps instead of being cut off.
    func noteWraps() -> some View {
        fixedSize(horizontal: false, vertical: true)
    }
}
