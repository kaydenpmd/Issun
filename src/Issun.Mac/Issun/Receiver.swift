import Foundation
import Observation

/// Issun's receiver, the Windows app's own code published for the Mac
/// (src/Issun.Receiver), which runs from the app's Contents/MacOS. The app and the
/// receiver talk over the receiver's standard input and output, one JSON object a
/// line, and ReceiverLoop.cs says what each line holds. The receiver ends when its
/// input closes, so it never outlives the app. When it stops on its own, the app
/// starts it again, waiting longer each time.
///
/// The receiver writes Issun's log, and it's the file's only writer, because two
/// processes appending to one file on the Mac can overwrite each other's lines.
/// The app's own lines go to it through the receiver (log).
@MainActor @Observable
final class Receiver {
    private(set) var hello: Hello?
    private(set) var settings: ReceiverSettings?
    private(set) var snapshot: Snapshot?
    /// Today, for the menu, where a time on another day comes with its date. No
    /// snapshot comes when the day changes.
    private(set) var today = Date.now
    /// What's wrong, for the General pane and the menu. While the receiver
    /// isn't running, the app's own reason takes the receiver's place, because
    /// a receiver that stopped sends no snapshot to say why.
    var problems: Problems {
        var shown = reported
        shown.receiver = problem ?? shown.receiver
        return shown
    }
    /// What's wrong, from each snapshot (StatusText).
    private var reported = Problems()
    private(set) var running = false
    /// Why the receiver isn't running, when it should be.
    private(set) var problem: String?

    private let arguments: [String]
    @ObservationIgnored private var process: Process?
    @ObservationIgnored private var input: FileHandle?
    @ObservationIgnored private var startedAt = Date.distantPast
    @ObservationIgnored private var restarts = 0
    @ObservationIgnored private var stopping = false
    @ObservationIgnored private var nextID = 1
    @ObservationIgnored private var waiting: [Int: CheckedContinuation<Reply, Never>] = [:]
    /// Lines logged while no receiver was running, sent when the next one starts.
    @ObservationIgnored private var pendingLog: [LogMessage] = []

    // Nonisolated, so the app delegate can make it as its properties are made.
    nonisolated init(arguments: [String]) {
        self.arguments = arguments
    }

    /// The app's own arguments that the receiver takes too: --demo runs it on
    /// made-up data for screenshots, and --demo-phase and --demo-tailscale pick
    /// the demo's state, as on Windows.
    nonisolated static func demoArguments(_ arguments: [String]) -> [String] {
        var passed: [String] = []
        var index = arguments.startIndex
        while index < arguments.endIndex {
            switch arguments[index] {
            case "--demo":
                passed.append("--demo")
            case "--demo-phase", "--demo-tailscale":
                if index + 1 < arguments.endIndex {
                    passed += [arguments[index], arguments[index + 1]]
                    index += 1
                }
            default:
                break
            }
            index += 1
        }
        return passed
    }

    func start() {
        guard process == nil, !stopping else { return }
        guard let url = Bundle.main.url(forAuxiliaryExecutable: "issun-receiver") else {
            problem = "Issun’s receiver is missing from the app. Download Issun again."
            log("[ui] the receiver isn't in \(Bundle.main.bundlePath)/Contents/MacOS")
            return
        }
        let process = Process()
        process.executableURL = url
        process.arguments = arguments
        let toReceiver = Pipe()
        let fromReceiver = Pipe()
        process.standardInput = toReceiver
        process.standardOutput = fromReceiver
        process.terminationHandler = { ended in
            let status = ended.terminationStatus
            Task { @MainActor in self.ended(status: status) }
        }
        do {
            try process.run()
        } catch {
            problem = "Issun’s receiver couldn’t start. \(error.localizedDescription)"
            log("[ui] couldn't start the receiver: \(error)")
            restartLater()
            return
        }
        self.process = process
        input = toReceiver.fileHandleForWriting
        startedAt = .now
        running = true
        problem = nil
        // The lines from before the receiver ran go first, so the log keeps their order.
        for line in pendingLog {
            sendLog(line)
        }
        pendingLog.removeAll()
        log("[ui] started the receiver, process \(process.processIdentifier)\(arguments.isEmpty ? "" : " with \(arguments.joined(separator: " "))")")
        read(fromReceiver.fileHandleForReading)
    }

    /// Keeps today right past midnight. Called once, as the app starts.
    func followToday() {
        NotificationCenter.default.addObserver(forName: .NSCalendarDayChanged, object: nil, queue: .main) { _ in
            MainActor.assumeIsolated { self.today = .now }
        }
    }

    /// Asks the receiver to stop and waits for it, five seconds at most, then ends it.
    func stop() async {
        stopping = true
        guard let process, process.isRunning else { return }
        log("[ui] quitting, so the receiver is stopping")
        send(["op": "quit"])
        try? input?.close()
        for _ in 0..<50 where process.isRunning {
            try? await Task.sleep(for: .milliseconds(100))
        }
        if process.isRunning {
            NSLog("[ui] the receiver didn't stop within five seconds, so it was ended")
            process.terminate()
        }
    }

    /// A line for Issun's log, such as "[ui] menu: Settings…". Also goes to the
    /// Mac's own system log, where the UI tests read it. The receiver gets it in
    /// full and with its private values taken out, for the log Issun shares
    /// (LogMessage).
    func log(_ line: LogMessage) {
        NSLog("%@", line.full)
        if input == nil || !sendLog(line) {
            // A receiver that won't start would otherwise collect lines without end.
            if pendingLog.count < 500 {
                pendingLog.append(line)
            }
        }
    }

    @discardableResult
    private func sendLog(_ line: LogMessage) -> Bool {
        send(["op": "log", "line": line.full, "shared": line.shared])
    }

    /// Changes a setting the receiver keeps, and returns whether it did. `name` is what
    /// the log calls it.
    @discardableResult
    func change(_ setting: String, _ name: String, to on: Bool) async -> Bool {
        log("[ui] settings: \(name, privacy: .public) \(on ? "on" : "off", privacy: .public)")
        let reply = await request("settings", [setting: on])
        if !reply.ok {
            log("[ui] settings: \(name, privacy: .public) wasn't changed: \(reply.error ?? "no reason given")")
        }
        return reply.ok
    }

    /// Shares Issun's log with the developer, or stops, and returns what to tell the
    /// person when that couldn't be saved.
    func shareLog(_ share: Bool) async -> String? {
        await change("shareLog", "log sharing", to: share) ? nil : "This setting couldn’t be saved. Try again."
    }

    /// Sends a command and waits for the receiver's reply. A receiver that stops
    /// first answers for it with a failure.
    @discardableResult
    func request(_ op: String, _ fields: [String: Any] = [:]) async -> Reply {
        guard input != nil else {
            return .failed("Issun’s receiver isn’t running.")
        }
        let id = nextID
        nextID += 1
        var command = fields
        command["op"] = op
        command["id"] = id
        return await withCheckedContinuation { continuation in
            waiting[id] = continuation
            if !send(command) {
                waiting.removeValue(forKey: id)?.resume(returning: .failed("Issun couldn’t reach its receiver."))
            }
        }
    }

    @discardableResult
    private func send(_ command: [String: Any]) -> Bool {
        guard let input, let json = try? JSONSerialization.data(withJSONObject: command) else { return false }
        do {
            try input.write(contentsOf: json + [0x0A])
            return true
        } catch {
            NSLog("[ui] couldn't write to the receiver: %@", String(describing: error))
            return false
        }
    }

    /// The receiver's lines, read on a background thread and handled on the main one.
    private func read(_ output: FileHandle) {
        Task.detached {
            var line = Data()
            do {
                for try await byte in output.bytes {
                    if byte != 0x0A {
                        line.append(byte)
                        continue
                    }
                    let event = ReceiverEvent.decode(line)
                    line.removeAll(keepingCapacity: true)
                    await self.handle(event)
                }
            } catch {
                await self.log("[ui] couldn't read from the receiver: \(error)")
            }
        }
    }

    private func handle(_ event: ReceiverEvent?) {
        switch event {
        case .hello(let hello):
            self.hello = hello
            log("[ui] the receiver is \(hello.version, privacy: .public) (\(hello.commit, privacy: .public))")
        case .settings(let settings):
            self.settings = settings
        case .snapshot(let snapshot):
            self.snapshot = snapshot
            updateProblems(snapshot)
        case .reply(let reply):
            waiting.removeValue(forKey: reply.id)?.resume(returning: reply)
        case .alreadyRunning:
            log("[ui] another receiver is running for this user")
        case nil:
            // Never the line itself, which may hold the key.
            log("[ui] couldn't read a line from the receiver")
        }
    }

    /// Works out what's wrong now, and logs each problem as it appears, changes and goes.
    private func updateProblems(_ s: Snapshot) {
        let now = Problems(
            discord: StatusText.discordProblem(s.discord, showing: reported.discord),
            receiver: StatusText.receiverProblem(s.server, settingsFile: hello?.settingsFile))
        for (name, before, after) in [("Discord", reported.discord, now.discord),
                                      ("receiver", reported.receiver, now.receiver)] where before != after {
            if let after {
                log("[ui] \(name, privacy: .public) problem: \(after)")
            } else {
                log("[ui] \(name, privacy: .public) problem gone")
            }
        }
        reported = now
    }

    private func ended(status: Int32) {
        process = nil
        input = nil
        running = false
        for continuation in waiting.values {
            continuation.resume(returning: .failed("Issun’s receiver stopped."))
        }
        waiting.removeAll()
        log("[ui] the receiver ended with status \(status)")
        guard !stopping else { return }
        // The receiver's own code for "another receiver is running" (Program.cs).
        if status == 3 {
            problem = "Another copy of Issun is already running on this Mac."
            return
        }
        problem = "Issun’s receiver stopped, so Issun is starting it again."
        // One that ran for a minute has its next restart come quickly again.
        if Date.now.timeIntervalSince(startedAt) > 60 {
            restarts = 0
        }
        restartLater()
    }

    private func restartLater() {
        let delays = [1, 2, 5, 10, 30]
        let seconds = delays[min(restarts, delays.count - 1)]
        restarts += 1
        log("[ui] starting the receiver again in \(seconds) s")
        Task {
            try? await Task.sleep(for: .seconds(seconds))
            start()
        }
    }
}
