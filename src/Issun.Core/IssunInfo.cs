using System.Reflection;

namespace Issun.Core;

/// <summary>
/// Which build this is. The version is the date of the commit CI built, with
/// the dev label Directory.Build.props sets, and CI supplies the short SHA.
/// There's no build number, the owner's choice of Dec 17, 2026.
/// </summary>
public static class IssunInfo
{
    private static readonly Assembly Assembly = typeof(IssunInfo).Assembly;

    /// <summary>
    /// The version people see, in the window and in Settings › Apps, such as
    /// "2026.12.17-dev". Two builds of one day share it.
    /// </summary>
    public static string Version { get; } =
        (Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0")
        .Split('+')[0];

    /// <summary>The short SHA of the commit built, such as "a1b2c3d", or "local" for a build made outside CI and the tools.</summary>
    public static string Commit { get; } = Metadata("IssunCommit") ?? "local";

    /// <summary>
    /// A build from CI or from tools/install-local.ps1 and tools/sandbox/run.ps1,
    /// which name its commit. Only these install themselves and point Windows'
    /// startup entry and the Start menu at themselves, because a local build
    /// runs out of a bin folder.
    /// </summary>
    public static bool IsRelease { get; } = Commit != "local";

    /// <summary>
    /// The version and the commit, which tell two builds of one day apart:
    /// "2026.12.17-dev (a1b2c3d)", or "0.0.0-dev (local)".
    /// </summary>
    public static string VersionAndCommit { get; } = WithCommit(Version, Commit);

    /// <summary>
    /// Body of GET /version, value of the X-Ammy-Relay header, the first line
    /// of every run and the version half of every uptime-log stamp:
    /// "issun 2026.12.17-dev (a1b2c3d)".
    /// </summary>
    public static string Wire { get; } = $"issun {VersionAndCommit}";

    /// <summary>
    /// A version with its commit in parentheses, "2026.12.17-dev (a1b2c3d)",
    /// or the version alone when there's no commit, as from a phone build of
    /// before Dec 17, 2026, whose version holds its build number.
    /// </summary>
    public static string WithCommit(string version, string? commit) =>
        commit is null ? version : $"{version} ({commit})";

    /// <summary>A value the build stamped into Issun.Core's assembly metadata, such as IssunCommit, or null.</summary>
    internal static string? Metadata(string key) =>
        Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == key)?.Value;
}
