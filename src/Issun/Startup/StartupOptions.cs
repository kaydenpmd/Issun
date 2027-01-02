using System.Globalization;

namespace Issun.Startup;

public enum ThemeChoice { System, Light, Dark }

/// <summary>
/// The command line, parsed. Unknown arguments are reported rather than
/// ignored. A mistyped --backgorund in a Run key would otherwise open the
/// window at every logon with nothing saying why.
/// </summary>
public sealed record StartupOptions
{
    /// <summary>--demo: run on made-up data. Receives nothing, sends nothing, writes nothing to Issun's data folders.</summary>
    public bool Demo { get; init; }

    /// <summary>--background: start hidden in the tray. What the Start with Windows entry passes.</summary>
    public bool Background { get; init; }

    /// <summary>--screenshot &lt;png&gt;: render the window's content offscreen to this file and exit. Always on the demo host. Empty when no file was named, which Screenshot refuses.</summary>
    public string? ScreenshotPath { get; init; }

    /// <summary>--theme light|dark: force a theme instead of following Windows. For screenshots of both.</summary>
    public ThemeChoice Theme { get; init; } = ThemeChoice.System;

    /// <summary>--expanded: open every collapsed section before a screenshot.</summary>
    public bool Expanded { get; init; }

    /// <summary>--demo-phase N: start the demo's script at step N, to screenshot a particular state.</summary>
    public int DemoPhase { get; init; }

    /// <summary>--demo-tailscale N: the demo's Tailscale state, for screenshots: 0 not installed, 1 not signed in, 2 Funnel and Run unattended off, 3 both on.</summary>
    public int? DemoTailscale { get; init; }

    /// <summary>--demo-sources N: how many sources the demo has connected, for screenshots of the list under Status.</summary>
    public int DemoSources { get; init; } = 1;

    /// <summary>--uninstall: what Settings › Apps runs once the person has said yes there. Removes Issun and leaves the settings and logs.</summary>
    public bool Uninstall { get; init; }

    /// <summary>--setup-page N (with --screenshot): render the setup window on page N (0 to 3) instead of the main window.</summary>
    public int? SetupPage { get; init; }

    /// <summary>--press-next (with --setup-page): press Next just before the render, to show it waiting on its check.</summary>
    public bool PressNext { get; init; }

    public IReadOnlyList<string> Problems { get; init; } = [];

    /// <summary>
    /// A screenshot never runs the real host. It must be safe to take while the
    /// real Issun is running, so it can't bind the port, open Discord's pipe or
    /// write settings.
    /// </summary>
    public bool UsesDemoHost => Demo || ScreenshotPath is not null;

    public static StartupOptions Parse(IReadOnlyList<string> args)
    {
        var options = new StartupOptions();
        var problems = new List<string>();

        for (var i = 0; i < args.Count; i++)
        {
            var arg = args[i];
            string? Next()
            {
                if (i + 1 < args.Count && !args[i + 1].StartsWith("--", StringComparison.Ordinal))
                    return args[++i];
                problems.Add($"{arg} needs a value");
                return null;
            }

            switch (arg.ToLowerInvariant())
            {
                case "--demo":
                    options = options with { Demo = true };
                    break;
                case "--background":
                    options = options with { Background = true };
                    break;
                case "--demo-tailscale":
                    if (Next() is { } ts)
                    {
                        if (int.TryParse(ts, NumberStyles.None, CultureInfo.InvariantCulture, out var tsn) && tsn <= 3)
                            options = options with { DemoTailscale = tsn };
                        else
                            problems.Add($"--demo-tailscale takes 0 to 3, not {ts}");
                    }
                    break;
                case "--demo-sources":
                    if (Next() is { } count)
                    {
                        if (int.TryParse(count, NumberStyles.None, CultureInfo.InvariantCulture, out var sources) && sources is >= 1 and <= 6)
                            options = options with { DemoSources = sources };
                        else
                            problems.Add($"--demo-sources takes 1 to 6, not {count}");
                    }
                    break;
                case "--uninstall":
                    options = options with { Uninstall = true };
                    break;
                case "--setup-page":
                    if (Next() is { } page)
                    {
                        if (int.TryParse(page, NumberStyles.None, CultureInfo.InvariantCulture, out var p) && p <= 3)
                            options = options with { SetupPage = p };
                        else
                            problems.Add($"--setup-page takes 0 to 3, not {page}");
                    }
                    break;
                case "--press-next":
                    options = options with { PressNext = true };
                    break;
                case "--expanded":
                    options = options with { Expanded = true };
                    break;
                case "--screenshot":
                    options = options with { ScreenshotPath = Next() ?? "" };
                    break;
                case "--theme":
                    switch (Next()?.ToLowerInvariant())
                    {
                        case "light": options = options with { Theme = ThemeChoice.Light }; break;
                        case "dark": options = options with { Theme = ThemeChoice.Dark }; break;
                        case "system": options = options with { Theme = ThemeChoice.System }; break;
                        case null: break;
                        case var other: problems.Add($"--theme takes light, dark or system, not {other}"); break;
                    }
                    break;
                case "--demo-phase":
                    if (Next() is { } n)
                    {
                        if (int.TryParse(n, NumberStyles.None, CultureInfo.InvariantCulture, out var phase))
                            options = options with { DemoPhase = phase };
                        else
                            problems.Add($"--demo-phase takes a number, not {n}");
                    }
                    break;
                default:
                    problems.Add($"unknown argument {arg}");
                    break;
            }
        }

        return options with { Problems = problems };
    }
}
