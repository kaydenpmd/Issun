/// Setup's pages in order, the steps Issun's setup has on Windows, each with its title
/// and what it's for. GNOME and KDE have the first three. The first two pages have the
/// owner's words from Windows, their titles in title-style capitals, as Setup
/// Assistant's are, with "Mac" for "PC". The third has Apple's own name for the
/// setting, the heading System Settings gives the list of apps that open at login. The
/// last is Ammy's App Analytics page on the iPhone, whose title is Setup Assistant's.
enum SetupPage: Int {
    case tailscale
    case relay
    case login
    case analytics

    var previous: SetupPage? { SetupPage(rawValue: rawValue - 1) }
    var next: SetupPage? { SetupPage(rawValue: rawValue + 1) }

    var title: String {
        switch self {
        case .tailscale: "Make This Mac Reachable with a Tailscale Funnel"
        case .relay: "Connect Your Relay"
        case .login: "Open at Login"
        case .analytics: "App Analytics"
        }
    }

    var explanation: String {
        switch self {
        case .tailscale: "This step will give your Mac a persistent address to connect to. Without one, you’ll be stuck with a rotating IP address. Tailscale is a free service."
        case .relay: "Complete these fields in the service that you’re connecting to Issun."
        case .login: "Issun keeps showing what’s playing on Discord while its windows are closed. To quit it, click its icon in the menu bar, then choose Quit Issun."
        case .analytics: "Help Kayden improve Issun by choosing to share app activity and errors with him. Names, songs, addresses, and file locations are never shared. You can change your decision later in Issun’s settings."
        }
    }
}
