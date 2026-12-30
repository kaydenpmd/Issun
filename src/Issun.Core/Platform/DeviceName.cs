using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;

namespace Issun.Core.Platform;

/// <summary>
/// This computer's name as its own settings show it: Device name in Windows'
/// Settings, Name under About in a Mac's, and Device Name in GNOME's. RelayServer
/// tells it to whoever sends the key. Nobody can change it in Issun, no screen
/// shows it and no line in the log has it, as the owner asked on Dec 30, 2026.
/// </summary>
internal sealed partial class DeviceName(IProcessRunner runner)
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    private string? _problem;

    /// <summary>
    /// The name. It's the host name on Windows, where the two are one, and
    /// wherever the settings have no name or can't be asked, as GNOME's own
    /// settings do it. Environment.MachineName is Windows' older form of it, in
    /// capitals and at most 15 characters long.
    /// </summary>
    public async Task<string> ReadAsync(CancellationToken ct)
    {
        var name = "";
        if (OperatingSystem.IsMacOS())
            name = (await AskAsync("/usr/sbin/scutil", ["--get", "ComputerName"], ct)).Trim();
        else if (OperatingSystem.IsLinux())
            name = FromGdbus(await AskAsync("gdbus",
                ["call", "--system", "--dest", "org.freedesktop.hostname1", "--object-path", "/org/freedesktop/hostname1",
                    "--method", "org.freedesktop.DBus.Properties.Get", "org.freedesktop.hostname1", "PrettyHostname"], ct));
        return name.Length > 0 ? name : Dns.GetHostName();
    }

    /// <summary>What the command prints, or "" when it fails. A failure is logged when it isn't the last one again.</summary>
    private async Task<string> AskAsync(string program, string[] arguments, CancellationToken ct)
    {
        var result = await runner.RunAsync(program, arguments, Timeout, ct);
        var problem = result.Succeeded ? null
            : result.StartError ?? (result.TimedOut ? "no answer in time" : result.StdErr.Trim());
        if (problem is not null && problem != _problem)
            Log.Write($"[init] couldn't read this computer's name from its settings, so it's the host name: {Path.GetFileName(program):public}: {problem}");
        _problem = problem;
        return result.Succeeded ? result.StdOut : "";
    }

    /// <summary>
    /// The name in gdbus's answer, <c>(&lt;'Example’s PC'>,)</c>, or "" for any
    /// other text. GLib prints a string with a single quote in it in double
    /// quotes, puts a backslash before a backslash or the quote, and writes a
    /// character that doesn't show, such as the joiner in an emoji of two, as
    /// its number (g_variant_print).
    /// </summary>
    internal static string FromGdbus(string answer) =>
        Escape().Replace(Answer().Match(answer).Groups[2].Value, escape => escape.Length > 2
            ? char.ConvertFromUtf32(int.Parse(escape.ValueSpan[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture))
            : escape.Groups[1].Value);

    [GeneratedRegex(@"^\(<(['""])(.*)\1>,\)$")]
    private static partial Regex Answer();

    [GeneratedRegex(@"\\(u[0-9a-f]{4}|U[0-9a-f]{8}|.)")]
    private static partial Regex Escape();
}
