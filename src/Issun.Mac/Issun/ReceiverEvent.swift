import Foundation

/// A line from the receiver, as ReceiverEvents in ReceiverProtocol.cs writes it.
enum ReceiverEvent {
    case hello(Hello)
    case settings(ReceiverSettings)
    case snapshot(Snapshot)
    case reply(Reply)
    case alreadyRunning

    /// Nil for a line that isn't one of these.
    static func decode(_ line: Data) -> ReceiverEvent? {
        let decoder = JSONDecoder()
        guard let kind = try? decoder.decode(Kind.self, from: line) else { return nil }
        switch kind.event {
        case "hello": return (try? decoder.decode(Hello.self, from: line)).map(ReceiverEvent.hello)
        case "settings": return (try? decoder.decode(ReceiverSettings.self, from: line)).map(ReceiverEvent.settings)
        case "snapshot": return (try? decoder.decode(Snapshot.self, from: line)).map(ReceiverEvent.snapshot)
        case "reply": return (try? decoder.decode(Reply.self, from: line)).map(ReceiverEvent.reply)
        case "alreadyRunning": return .alreadyRunning
        default: return nil
        }
    }

    private struct Kind: Decodable {
        let event: String
    }
}

/// Which receiver is running, the log it writes, for Open Log, and the settings
/// file, which the advice for a taken port names.
struct Hello: Decodable {
    let version: String
    let commit: String
    let firstRun: Bool
    let logFile: String?
    let settingsFile: String
}

/// The settings the app shows. The key is among them, so the app never logs them.
struct ReceiverSettings: Decodable, Equatable {
    let key: String
    let port: Int
    /// Whether Issun shares its log with the developer. Nil until somebody has changed the switch.
    let shareLog: Bool?
}

struct Reply: Decodable {
    let id: Int
    let ok: Bool
    /// Why a command failed, when it did.
    let error: String?
    /// Tailscale's output, for enableFunnel.
    let output: String?
    /// The check-in history, for uptimeSummary.
    let text: String?

    static func failed(_ error: String) -> Reply {
        Reply(id: 0, ok: false, error: error, output: nil, text: nil)
    }
}

/// Everything the menu and the settings window show, as Windows' HostSnapshot has it.
struct Snapshot: Decodable, Equatable {
    struct Track: Decodable, Equatable {
        let title: String
        let artist: String
        let album: String
    }

    struct Discord: Decodable, Equatable {
        /// connected, connecting or disconnected.
        let state: String
        let detail: String?
    }

    struct Server: Decodable, Equatable {
        let listening: Bool
        let port: Int
        let error: String?
        /// The port is why the receiver isn't listening: another program has it.
        /// Another port fixes it.
        let portUnavailable: Bool
    }

    struct Tailscale: Decodable, Equatable {
        let installed: Bool
        let running: Bool
        let dnsName: String?
        let funnelOn: Bool
        let funnelTargetsPort: Bool
        let detail: String?

        /// Funnel is on and sends the internet's requests to Issun's port, as
        /// Core's TailscaleStatus.FunnelReachesIssun.
        var funnelReachesIssun: Bool { funnelOn && funnelTargetsPort }
    }

    /// The source's current track. Nil when it isn't playing or has gone quiet.
    let track: Track?
    let artworkUrl: String?
    let explicit: Bool
    /// When the source last checked in, in seconds since 1970. 0 before it ever has.
    let lastCheckinAt: Double
    let phoneSilent: Bool
    let phoneVersion: String
    let sourceName: String?
    /// The device the source runs on, such as "iPhone". Nil when it sends no name
    /// for it. People put their own names in it, so no log line has it.
    let sourceDevice: String?
    let diagSummary: String
    let discord: Discord
    let server: Server
    /// Nil until the receiver has checked Tailscale.
    let tailscale: Tailscale?
    /// What goes in the source's Endpoint field.
    let endpointUrl: String?
}
