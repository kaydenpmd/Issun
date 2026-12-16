/// The Settings window's panes, kept between launches by their raw values, which
/// earlier builds stored as plain strings.
enum SettingsPane: String {
    case general
    case source
    case diagnostics
}
