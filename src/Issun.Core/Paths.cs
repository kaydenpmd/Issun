namespace Issun.Core;

/// <summary>
/// Where Issun keeps things. Never beside the program. A single-file download
/// ends up wherever the browser put it, and moving it must not lose settings.
///
/// On Windows, settings roam with the profile (%APPDATA%\Issun). Logs, the
/// uptime log and the uploaded-artwork cache are machine-local
/// (%LOCALAPPDATA%\Issun).
///
/// On the Mac, settings and the uploaded-artwork cache are in
/// ~/Library/Application Support/Issun, and the log and the uptime log are in
/// ~/Library/Logs/Issun, where Console finds a program's logs.
///
/// On Linux, since Dec 18, 2026, they're in the folders of the XDG Base
/// Directory Specification: settings in ~/.config/issun, the uploaded-artwork
/// cache in ~/.local/share/issun, and the log and the uptime log in
/// ~/.local/state/issun, the folder the specification gives logs. Flatpak sets
/// those three variables to folders of the app's own under
/// ~/.var/app/io.github.kaydenpmd.Issun, so the Flatpak's files are there.
///
/// Setting ISSUN_HOME puts all of it under that one folder instead, for tests,
/// and for running a second copy without touching the real one.
/// </summary>
public static class Paths
{
    private static string? Home => Environment.GetEnvironmentVariable("ISSUN_HOME") is { Length: > 0 } h ? h : null;

#if WINDOWS
    public static string ConfigDir =>
        Home ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Issun");

    public static string DataDir =>
        Home ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Issun");

    /// <summary>Where the log and the uptime log are.</summary>
    public static string LogDir => DataDir;
#else
    private static string Library => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library");

    public static string ConfigDir => Home ?? (OperatingSystem.IsLinux()
        ? Xdg("XDG_CONFIG_HOME", ".config")
        : Path.Combine(Library, "Application Support", "Issun"));

    public static string DataDir => Home ?? (OperatingSystem.IsLinux() ? Xdg("XDG_DATA_HOME", ".local/share") : ConfigDir);

    /// <summary>Where the log and the uptime log are.</summary>
    public static string LogDir => Home ?? (OperatingSystem.IsLinux()
        ? Xdg("XDG_STATE_HOME", ".local/state")
        : Path.Combine(Library, "Logs", "Issun"));

    private static string Xdg(string variable, string fallback) => XdgFolder(
        Environment.GetEnvironmentVariable, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), variable, fallback);

    /// <summary>
    /// Issun's folder in one of the specification's folders: the variable's
    /// folder, or <paramref name="fallback"/> in the home folder when the
    /// variable is unset. A variable that isn't an absolute path counts as
    /// unset, as the specification asks.
    /// </summary>
    internal static string XdgFolder(Func<string, string?> environment, string home, string variable, string fallback) =>
        Path.Combine(environment(variable) is { Length: > 0 } set && Path.IsPathRooted(set) ? set : Path.Combine(home, fallback), "issun");
#endif

    public static string SettingsFile => Path.Combine(ConfigDir, "settings.json");
    public static string LogFile => Path.Combine(LogDir, "issun.log");

    /// <summary>The log without its private values, waiting to go to the developer (<see cref="LogOutbox"/>).</summary>
    public static string SharedLog => Path.Combine(LogDir, "shared.log");

    /// <summary>
    /// The source's check-in history. Named ammy-uptime.log, relay.py's name for
    /// it, until Sept 23, 2026; IssunHost moves a file by that name here once.
    /// </summary>
    public static string UptimeLog => Path.Combine(LogDir, "uptime.log");

    /// <summary>Where builds before Sept 23, 2026, kept <see cref="UptimeLog"/>.</summary>
    public static string LegacyUptimeLog => Path.Combine(DataDir, "ammy-uptime.log");

    public static string ArtCache => Path.Combine(DataDir, "art_cache");
}
