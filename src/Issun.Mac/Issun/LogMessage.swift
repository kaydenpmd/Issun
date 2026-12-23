import Foundation

/// Whether a value in a log line goes to the developer as it is, in the line
/// that log sharing sends (LogSharing.swift). The app's own log has every
/// value either way.
enum LogPrivacy: Sendable {
    /// The value goes as it is. Only for a value from a list that the code or
    /// the system knows: a state, a route's port type, a version, a device
    /// model. Never for text that a person typed or named, text from another
    /// device, a server or the internet, a file's location, a link, an
    /// address or an error's message.
    case `public`
    /// The value goes as "<private>". For the number of a song, an album, an
    /// account or a device, such as an Apple Music ID.
    case `private`
}

/// One line for the log, made in two forms at once: in full, for the app's
/// own log, and with its private values taken out, for log sharing. As in
/// Apple's `Logger`, a value is private unless the code says it isn't:
///
/// - The words in the code are public, and so are numbers, dates, and true
///   and false.
/// - An enum gives its case's name alone, because a case can hold a value:
///   `connecting("LVS-Edge")` is `connecting` in the shared line.
/// - An error gives its type and number, such as `NSURLErrorDomain -1009`.
///   Its message is only in the app's own log, because it may name a file,
///   an address or a person.
/// - Every other value, text above all, is "<private>" in the shared line,
///   unless its interpolation says `privacy: .public`. An empty value stays
///   empty, so the shared line shows that something wasn't set.
/// - An identifier of an item's type, such as a pasted item's, goes as it is
///   when it's the system's, starting with "public." or "com.apple.", and is
///   private otherwise, because it can name the app the item came from.
/// - A message inside another message keeps its own private values, so a
///   helper that builds part of a line returns a `LogMessage`, not a string.
///
/// `LogFile.write("[push] took \(ms) ms")` makes one of these by itself. In
/// Ammy and Albums `LogFile.write` takes nothing else, so a line that was put
/// together as a string before it got there doesn't compile until it's made
/// one of these, with its values marked. Its `description` is the full line,
/// for Nuzzle's log, which takes strings and shares only the words each call
/// gives it.
///
/// The design is logs/NOTES.md in the site's repository, kaydenpmd/apps.
/// Ammy, Albums, Nuzzle and Issun's Mac app have the same file, byte for
/// byte, and Ammy's tests/log-sharing tests it. A fix to one goes to the
/// others.
struct LogMessage: ExpressibleByStringInterpolation, CustomStringConvertible, Equatable, Sendable {
    /// What a private value becomes in the shared line.
    static let hidden = "<private>"

    /// The line with every value, for the app's own log.
    let full: String
    /// The line with each private value as "<private>", for the developer.
    let shared: String

    var description: String { full }

    init(stringLiteral value: String) {
        full = value
        shared = value
    }

    init(stringInterpolation: Interpolation) {
        full = stringInterpolation.full
        shared = stringInterpolation.shared
    }

    private init(full: String, shared: String) {
        self.full = full
        self.shared = shared
    }

    /// Two parts of a line, one after the other, each with its own private
    /// values, for a line too long for one string literal. A plain string
    /// can't be either part.
    static func + (lhs: LogMessage, rhs: LogMessage) -> LogMessage {
        LogMessage(full: lhs.full + rhs.full, shared: lhs.shared + rhs.shared)
    }

    struct Interpolation: StringInterpolationProtocol {
        fileprivate var full = ""
        fileprivate var shared = ""

        init(literalCapacity: Int, interpolationCount: Int) {
            full.reserveCapacity(literalCapacity + 16 * interpolationCount)
            shared.reserveCapacity(literalCapacity + 16 * interpolationCount)
        }

        mutating func appendLiteral(_ literal: String) {
            full += literal
            shared += literal
        }

        /// Text, private unless marked public.
        mutating func appendInterpolation(_ value: some StringProtocol, privacy: LogPrivacy = .private) {
            append(String(value), privacy)
        }

        /// A whole number, public unless marked private.
        mutating func appendInterpolation(_ value: some BinaryInteger, privacy: LogPrivacy = .public) {
            append(String(describing: value), privacy)
        }

        /// A number with a fraction, public unless marked private.
        mutating func appendInterpolation(_ value: some BinaryFloatingPoint, privacy: LogPrivacy = .public) {
            append(String(describing: value), privacy)
        }

        /// True or false, public.
        mutating func appendInterpolation(_ value: Bool) {
            append(String(value), .public)
        }

        /// A date, public unless marked private.
        mutating func appendInterpolation(_ value: Date, privacy: LogPrivacy = .public) {
            append(String(describing: value), privacy)
        }

        /// An error: its message and its type and number in the app's own
        /// log, and its type and number alone in the shared line. An error
        /// made in Swift, such as a DecodingError, gives its whole
        /// description in the app's own log, because its localized message
        /// is only "The operation couldn't be completed" and leaves out
        /// which case it is and what it holds.
        mutating func appendInterpolation(_ error: some Error) {
            let bridged = error as NSError
            let number = "\(bridged.domain) \(bridged.code)"
            let fromFoundation = error is CustomNSError || error is LocalizedError || type(of: error) is NSError.Type
            let message = fromFoundation ? error.localizedDescription : String(describing: error)
            append("\(message) (\(number))", number)
        }

        /// Identifiers of an item's types, joined with commas, such as
        /// "public.url, public.plain-text". One of the system's, starting
        /// with "public." or "com.apple.", goes as it is, and any other is
        /// private, because it can name the app the item came from.
        mutating func appendInterpolation(typeIdentifiers: [String]) {
            for (index, identifier) in typeIdentifiers.enumerated() {
                if index > 0 {
                    appendLiteral(", ")
                }
                let system = identifier.hasPrefix("public.") || identifier.hasPrefix("com.apple.")
                append(identifier, system ? .public : .private)
            }
        }

        /// One identifier of an item's type, by the same rule.
        mutating func appendInterpolation(typeIdentifier: String) {
            appendInterpolation(typeIdentifiers: [typeIdentifier])
        }

        /// A part of a line that something else made, with its own private
        /// values.
        mutating func appendInterpolation(_ part: LogMessage) {
            append(part.full, part.shared)
        }

        /// Any other value. An enum gives its case's name, and anything else
        /// is private. `privacy:` overrides either.
        mutating func appendInterpolation<Value>(_ value: Value, privacy: LogPrivacy? = nil) {
            let text = String(describing: value)
            if let privacy {
                append(text, privacy)
                return
            }
            let mirror = Mirror(reflecting: value)
            guard mirror.displayStyle == .enum else {
                append(text, .private)
                return
            }
            // A case that holds a value has it as its one child, labeled with
            // the case's name.
            append(text, mirror.children.first?.label ?? text)
        }

        /// An empty value is empty in the shared line too, so that the line
        /// shows that something wasn't set.
        private mutating func append(_ text: String, _ privacy: LogPrivacy) {
            append(text, privacy == .public || text.isEmpty ? text : LogMessage.hidden)
        }

        private mutating func append(_ text: String, _ sharedText: String) {
            full += text
            shared += sharedText
        }
    }
}
