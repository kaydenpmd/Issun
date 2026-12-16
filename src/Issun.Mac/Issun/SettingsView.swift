import AppKit
import SwiftUI

/// A pane for each group of Issun's settings, chosen from the window's toolbar,
/// with the window titled by the pane shown (HIG, Settings). Each pane has the
/// Mac's columns: labels ending in a colon, lined up on the right of a column,
/// with their controls after them. Source is a form in that style. The others are
/// grids, because they have Calendar's separators (GroupSeparator). A setting takes
/// effect when it's changed, so there's no Apply button.
struct SettingsView: View {
    let receiver: Receiver
    let loginItem: LoginItem
    @Binding var showInMenuBar: Bool
    let openSetup: @MainActor () -> Void
    // The HIG asks that the window open on the pane people used last.
    @AppStorage("settingsPane") private var pane = "general"

    var body: some View {
        TabView(selection: $pane) {
            Tab("General", systemImage: "gearshape", value: "general") {
                GeneralPane(receiver: receiver, loginItem: loginItem, showInMenuBar: $showInMenuBar, openSetup: openSetup)
            }
            Tab("Status", systemImage: "network", value: "status") {
                StatusPane(receiver: receiver)
            }
            Tab("Source", systemImage: "antenna.radiowaves.left.and.right", value: "source") {
                Form {
                    // The owner's heading on Windows. Apple's settings windows have
                    // no heading inside a pane to copy, so it keeps sentence-style capitals.
                    Section("Connect your relay") {
                        SourceRows(receiver: receiver, tag: "settings")
                    }
                }
            }
            Tab("Diagnostics", systemImage: "stethoscope", value: "diagnostics") {
                DiagnosticsPane(receiver: receiver)
            }
        }
        .scenePadding(.vertical)
        // Calendar 27.0 keeps a pane's content and its separators 36 points from
        // each side of the window, and only its Help button 19 (run 49780658215).
        // No system value gives the 36.
        .padding(.horizontal, 36)
        // No system value gives a settings pane's width. 500 is a judgment.
        // Calendar's settings window on macOS 27 is 629 points wide, and its
        // labels are longer than Issun's (run 49772134193).
        .frame(width: 500)
        .onAppear { receiver.log("[ui] settings window opened on \(pane)") }
        .onChange(of: pane) { receiver.log("[ui] settings pane: \(pane)") }
    }
}

/// Windows' Settings section, with Start with Windows as Open at login.
struct GeneralPane: View {
    let receiver: Receiver
    let loginItem: LoginItem
    @Binding var showInMenuBar: Bool
    let openSetup: @MainActor () -> Void
    @State private var port = ""
    @State private var portProblem: String?
    @FocusState private var portFocused: Bool

    var body: some View {
        Grid(alignment: .leadingFirstTextBaseline, verticalSpacing: settingsRowSpacing) {
            settingsRow {
                OpenAtLoginToggle(receiver: receiver, loginItem: loginItem)
            }
            settingsRow {
                // People decide whether the menu bar extra shows, in the app's
                // settings (HIG, "Menu bar extras").
                Toggle("Show in menu bar", isOn: $showInMenuBar)
            }
            GroupSeparator()
            settingsRow {
                Toggle(isOn: publicRead) {
                    VStack(alignment: .leading) {
                        Text("Public now playing")
                        Text("Lets a web page read what you’re playing from this Mac’s address without the key.")
                            .noteStyle()
                    }
                }
            }
            settingsRow("Port:") {
                VStack(alignment: .leading) {
                    // Room for five digits. No system value gives a number field's width.
                    TextField("Port", text: $port)
                        .frame(width: 60)
                        .focused($portFocused)
                        .onSubmit(applyPort)
                    Text(portProblem ?? "Where Issun listens on this Mac. Tailscale Funnel has to point at the same port.")
                        .noteStyle()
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
        }
        .onChange(of: showInMenuBar) { receiver.log("[ui] settings: show in menu bar \(showInMenuBar ? "on" : "off")") }
        // The field follows the setting, except while someone is typing in it.
        .onChange(of: receiver.settings?.port, initial: true) { _, saved in
            if !portFocused, let saved {
                port = String(saved)
            }
        }
        // Leaving the field applies it, as pressing Return does.
        .onChange(of: portFocused) { _, focused in
            if !focused {
                applyPort()
            }
        }
    }

    private var publicRead: Binding<Bool> {
        Binding {
            receiver.settings?.publicRead ?? false
        } set: { on in
            receiver.log("[ui] settings: public now playing \(on ? "on" : "off")")
            Task {
                let reply = await receiver.request("settings", ["publicRead": on])
                if !reply.ok {
                    receiver.log("[ui] settings: public now playing wasn't changed: \(reply.error ?? "no reason given")")
                }
            }
        }
    }

    private func applyPort() {
        guard let saved = receiver.settings?.port else { return }
        let typed = port.trimmingCharacters(in: .whitespaces)
        guard !typed.isEmpty, typed.allSatisfy({ $0.isASCII && $0.isNumber }), let value = Int(typed), (1...65535).contains(value) else {
            // Windows' sentence (SettingsForm.cs).
            portProblem = "The port must be a whole number from 1 through 65535."
            receiver.log("[ui] settings: a port of \(typed.count) characters isn't a port, so it wasn't applied")
            return
        }
        portProblem = nil
        guard value != saved else { return }
        receiver.log("[ui] settings: port \(saved) -> \(value)")
        Task {
            let reply = await receiver.request("settings", ["port": value])
            if !reply.ok {
                portProblem = reply.error
                receiver.log("[ui] settings: the port wasn't changed: \(reply.error ?? "no reason given")")
            }
        }
    }
}

/// Open at login, in the General pane and the setup window.
struct OpenAtLoginToggle: View {
    let receiver: Receiver
    let loginItem: LoginItem
    @State private var problem: String?

    var body: some View {
        VStack(alignment: .leading) {
            Toggle("Open at login", isOn: Binding { loginItem.isOn } set: { change($0) })
            if let problem {
                Text(problem).noteStyle()
            }
        }
        // System Settings can change it while Issun runs.
        .onAppear { loginItem.refresh() }
    }

    private func change(_ on: Bool) {
        do {
            try loginItem.set(on)
            problem = nil
            receiver.log("[ui] open at login \(on ? "on" : "off"), now \(loginItem.status)")
        } catch {
            problem = "Issun couldn’t change its login item. \(error.localizedDescription)"
            receiver.log("[ui] couldn't turn open at login \(on ? "on" : "off"): \(error)")
        }
    }
}

/// Windows' Status section as sentences, with what to do about Tailscale.
struct StatusPane: View {
    let receiver: Receiver

    var body: some View {
        if let snapshot = receiver.snapshot {
            Grid(alignment: .leadingFirstTextBaseline, verticalSpacing: settingsRowSpacing) {
                settingsRow("Source:") {
                    // "Last push 12 sec. ago" changes with the clock alone.
                    TimelineView(.periodic(from: .now, by: 1)) { context in
                        Text(StatusText.source(snapshot, now: context.date))
                    }
                }
                settingsRow("Discord:") {
                    Text(StatusText.discord(snapshot.discord)).noteWraps()
                }
                settingsRow("Receiver:") {
                    Text(StatusText.receiver(snapshot.server)).noteWraps()
                }
                GroupSeparator()
                settingsRow("Tailscale:") {
                    TailscaleControls(receiver: receiver, snapshot: snapshot)
                }
            }
        } else {
            Text(receiver.problem ?? "Starting…")
        }
    }
}

/// Tailscale's state as a sentence, and what to do about it: Download Tailscale
/// when it isn't installed, Turn On Funnel whenever Funnel isn't reaching Issun,
/// as Windows offers it, and Check Again. What Tailscale answers shows under them.
struct TailscaleControls: View {
    let receiver: Receiver
    let snapshot: Snapshot
    @Environment(\.openURL) private var openURL
    @State private var output: String?
    @State private var busy = false

    var body: some View {
        VStack(alignment: .leading) {
            Text(StatusText.tailscale(snapshot.tailscale, port: snapshot.server.port)).noteWraps()
            HStack {
                if snapshot.tailscale?.installed == false {
                    Button("Download Tailscale") {
                        receiver.log("[ui] Download Tailscale")
                        // Tailscale's page for the Mac, which has both its versions.
                        openURL(URL(string: "https://tailscale.com/download/mac")!)
                    }
                }
                if StatusText.offerFunnel(snapshot.tailscale) {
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

/// Windows' "Connect your relay": the QR code, the endpoint, the key and whether
/// a source is checking in. The Source pane and the setup window show the same
/// rows, as Windows' setup page and main window do (the owner, Nov 12, 2026).
///
/// The endpoint field follows the endpoint Issun knows, Tailscale's, until it's
/// edited, and the QR code follows what's typed. As on Windows, nothing typed is
/// saved: the field is only for the code.
struct SourceRows: View {
    let receiver: Receiver
    /// The log lines' tag: "settings" or "setup", the window it's in.
    let tag: String
    @Environment(\.colorScheme) private var colorScheme
    /// Nil until the field is edited.
    @State private var typedEndpoint: String?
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

        // The label lines up with the first line of text beside it, so the
        // button comes first and the code goes on its own row under it.
        LabeledContent("QR code:") {
            Button(qrShown ? "Hide" : "Show") {
                qrShown.toggle()
                receiver.log("[ui] \(tag): QR code \(qrShown ? "shown" : "hidden")")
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
        LabeledContent("Endpoint:") {
            VStack(alignment: .leading) {
                HStack {
                    TextField("Endpoint", text: endpoint)
                        .labelsHidden()
                    Button("Copy") {
                        copy(endpoint.wrappedValue.trimmingCharacters(in: .whitespacesAndNewlines), "endpoint")
                    }
                    .disabled(endpoint.wrappedValue.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty)
                }
                if stale {
                    // Windows' sentence (PairingViewModel.cs).
                    Text("Enter an endpoint that starts with https://.").noteStyle()
                }
            }
        }
        LabeledContent("Key:") {
            VStack(alignment: .leading) {
                // The Mac's own mask for a secret, a bullet a character.
                Text(keyShown ? key : String(repeating: "•", count: key.count))
                    .monospaced()
                HStack {
                    Button(keyShown ? "Hide" : "Show") {
                        keyShown.toggle()
                        receiver.log("[ui] \(tag): key \(keyShown ? "shown" : "hidden")")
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
        LabeledContent("Status:") {
            // Until a source checks in, Windows shows a progress ring and the
            // owner's "Waiting...", then its success mark and "Connected" (Nov 12, 2026).
            if let s = receiver.snapshot, s.lastCheckinAt > 0, !s.phoneSilent {
                Label {
                    Text("Connected")
                } icon: {
                    Image(systemName: "checkmark.circle.fill")
                        .foregroundStyle(.green)
                }
            } else {
                HStack {
                    ProgressView().controlSize(.small)
                    Text("Waiting…")
                }
            }
        }
    }

    private struct CodeKey: Equatable {
        let payload: String
        let dark: Bool
    }

    private var endpoint: Binding<String> {
        Binding {
            typedEndpoint ?? receiver.snapshot?.endpointUrl ?? ""
        } set: { text in
            if typedEndpoint == nil {
                receiver.log("[ui] \(tag): endpoint edited")
            }
            typedEndpoint = text
        }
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
        receiver.log("[ui] \(tag): \(copied ? "copied the \(what)" : "couldn't copy the \(what)")")
    }

    private func newKey() {
        receiver.log("[ui] \(tag): making a new key")
        keyProblem = nil
        Task {
            let reply = await receiver.request("newKey")
            if reply.ok {
                keyShown = true
            } else {
                keyProblem = "Issun couldn’t create a new key. \(reply.error ?? "")"
                receiver.log("[ui] \(tag): couldn't make a new key: \(reply.error ?? "no reason given")")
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
        let url = URL(fileURLWithPath: path)
        receiver.log("[ui] diagnostics: \(open ? "Open Log" : "Show in Finder")")
        if open {
            NSWorkspace.shared.open(url)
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
