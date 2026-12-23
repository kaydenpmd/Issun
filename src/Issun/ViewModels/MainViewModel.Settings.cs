using Issun.Core;

namespace Issun.ViewModels;

// The Settings section: two switches that apply as they change, since Dec 26,
// 2026, as Nuzzle's do and as Issun's own do on the Mac, GNOME and KDE. They
// were check boxes that waited for Apply before that (HISTORY.md). A change
// that doesn't take puts its switch back, and a line in its card says why.
public sealed partial class MainViewModel
{
    private void InitSettings() => _publicRead = _host.Settings.PublicRead;

    private static string OnOff(bool value) => value ? "on" : "off";

    public bool PublicRead
    {
        get => _publicRead;
        set
        {
            if (!Set(ref _publicRead, value))
                return;
            Log.Write($"[ui] settings: Public now playing {OnOff(value):public}");
            _ = ApplyPublicReadAsync(value);
        }
    }
    private bool _publicRead;

    public string? PublicReadError { get => _publicReadError; private set => Set(ref _publicReadError, value); }
    private string? _publicReadError;

    private async Task ApplyPublicReadAsync(bool value)
    {
        PublicReadError = null;
        try
        {
            // Laid over the host's settings as they are now, so a change made
            // elsewhere, such as a new key, is kept.
            await _host.UpdateSettingsAsync(_host.Settings with { PublicRead = value });
        }
        catch (Exception ex)
        {
            Log.Write($"[ui] couldn't turn Public now playing {OnOff(value):public}: {ex:type}");
            PublicReadError = $"Couldn't save: {ex.Message}";
            Set(ref _publicRead, _host.Settings.PublicRead, nameof(PublicRead));
        }
    }

    // ─────────────────────────── Start with Windows ───────────────────────────

    /// <summary>The window's switch and the tray menu's tick: what Windows had when it was last read, or what was just asked of it.</summary>
    public bool StartWithWindows
    {
        get => _startWithWindows;
        set => ChangeStartWithWindows(value, "settings");
    }
    private bool _startWithWindows;

    public string? StartWithWindowsError { get => _startWithWindowsError; private set => Set(ref _startWithWindowsError, value); }
    private string? _startWithWindowsError;

    /// <param name="on">What the person chose.</param>
    /// <param name="from">Where they chose it, for the log: "settings" or "tray menu".</param>
    public void ChangeStartWithWindows(bool on, string from)
    {
        if (!Set(ref _startWithWindows, on, nameof(StartWithWindows)))
            return;
        Log.Write($"[ui] {from:public}: Start with Windows {OnOff(on):public}");
        StartWithWindowsError = null;
        _startWithWindowsAsked = on;
        _ = SettleStartWithWindowsAsync();
    }

    /// <summary>
    /// Reads it again, because the setup window changes it through the host, and this
    /// view model, made before setup ran, would otherwise go on showing the
    /// first reading, in the switch and the tray menu's tick both. Seen on
    /// Nov 12, 2026: setup's Yes, then an unticked Start with Windows in the
    /// tray menu.
    /// </summary>
    public void RefreshStartWithWindows() => _ = SettleStartWithWindowsAsync();

    /// <summary>
    /// Reads it for the tray menu as the menu opens, because Windows Settings
    /// and Task Manager can change it too. The window's switch follows. It's
    /// two quick registry reads, so the UI thread does them. While a change is
    /// on its way to Windows, what was asked counts.
    /// </summary>
    public bool ReadStartWithWindows()
    {
        if (!_settlingStartWithWindows)
            Set(ref _startWithWindows, _host.StartWithWindows, nameof(StartWithWindows));
        return _startWithWindows;
    }

    private bool? _startWithWindowsAsked;
    private bool _settlingStartWithWindows;

    /// <summary>
    /// Has Windows do what was asked, if anything was, and then shows what
    /// Windows has. One round at a time, so a switch turned again while Windows
    /// is busy ends where the person left it.
    /// </summary>
    private async Task SettleStartWithWindowsAsync()
    {
        if (_settlingStartWithWindows)
            return;
        _settlingStartWithWindows = true;
        try
        {
            while (true)
            {
                var asked = _startWithWindowsAsked;
                _startWithWindowsAsked = null;
                var (on, problem) = await Task.Run(() => ApplyStartWithWindows(asked));
                if (_startWithWindowsAsked is not null)
                    continue;
                if (asked is not null)
                    StartWithWindowsError = problem;
                Set(ref _startWithWindows, on, nameof(StartWithWindows));
                return;
            }
        }
        finally
        {
            _settlingStartWithWindows = false;
        }
    }

    /// <summary>On a worker thread, because the host reads and writes the registry for it.</summary>
    private (bool On, string? Problem) ApplyStartWithWindows(bool? asked) =>
        asked is { } value ? ApplyStartWithWindows(_host, value, "ui") : (_host.StartWithWindows, null);

    /// <summary>
    /// Turns Start with Windows on or off and reads it back, for this window's
    /// switch and for setup's last page, so that both say the same when
    /// Windows doesn't take the change. On a worker thread.
    /// </summary>
    /// <param name="tag">The log lines' tag, "ui" or "setup".</param>
    internal static (bool On, string? Problem) ApplyStartWithWindows(IIssunHost host, bool value, string tag)
    {
        try
        {
            host.StartWithWindows = value;
        }
        catch (Exception ex)
        {
            Log.Write($"[{tag:public}] couldn't turn start with Windows {OnOff(value):public}: {ex:type}");
            return (host.StartWithWindows, $"Couldn't change this: {ex.Message}");
        }

        // Read back rather than trusting the click, so what the switch shows is
        // what Windows will actually do at the next sign-in. A change that
        // didn't take and didn't throw is the kind of failure that
        // otherwise goes unnoticed until the morning Issun isn't running.
        var on = host.StartWithWindows;
        if (on == value)
            return (on, null);
        Log.Write($"[{tag:public}] start with Windows is still {OnOff(on):public} after turning it {OnOff(value):public}");
        return (on, $"Windows still has this {OnOff(on)}. The log might say why.");
    }
}
