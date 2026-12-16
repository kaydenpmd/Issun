using Issun.Core;

namespace Issun.ViewModels;

// The Settings section. Its settings wait for Apply. Public now playing is the
// one Setting it edits, since the port's field went on Dec 16, 2026 (the owner:
// "make it editable in the settings file only"), and with it the checks of
// what had been typed. Start with Windows waits for Apply too (the owner, Nov
// 12, 2026: "don't apply it straight away for the sake of consistency with the
// other settings"), though it isn't a Setting but the Run key; the tray menu's
// item still applies at once, having no Apply to wait for.
public sealed partial class MainViewModel
{
    public AsyncCommand ApplySettingsCommand { get; private set; } = null!;
    public Command RevertSettingsCommand { get; private set; } = null!;
    public Flash SettingsSaved { get; }

    private void InitSettings()
    {
        ApplySettingsCommand = new AsyncCommand("Apply settings", ApplySettingsAsync,
            ex => SettingsErrors = $"Couldn't save: {ex.Message}", () => SettingsDirty);
        RevertSettingsCommand = new Command(() =>
        {
            LoadFields(_host.Settings);
            _loading = true;
            try { StartWithWindowsField = _startWithWindows; }
            finally { _loading = false; }
            SettingsErrors = null;
            UpdateDirty();
        });
        // Only Apply changes Public now playing, so the field is loaded once.
        LoadFields(_host.Settings);
    }

    private async Task ApplySettingsAsync()
    {
        SettingsSaved.Clear();
        SettingsErrors = null;
        // Laid over the host's settings as they are now, not as the form loaded
        // them, so a change made elsewhere since, such as a new key, is kept.
        await _host.UpdateSettingsAsync(_host.Settings with { PublicRead = _publicRead });
        if (_startWithWindowsField != _startWithWindows)
        {
            Log.Write($"[ui] Apply: start with Windows {OnOff(_startWithWindowsField)}");
            _startWithWindows = _startWithWindowsField;
            Raise(nameof(StartWithWindows));
            await ApplyStartWithWindowsAsync(_startWithWindowsField);
        }
        UpdateDirty();
        SettingsSaved.Show("Saved");
    }

    private void LoadFields(Settings s)
    {
        _loading = true;
        try { PublicRead = s.PublicRead; }
        finally { _loading = false; }
        UpdateDirty();
    }

    private bool _loading;

    private void Edited()
    {
        if (_loading)
            return;
        SettingsSaved.Clear();
        UpdateDirty();
    }

    private void UpdateDirty()
    {
        SettingsDirty = _publicRead != _host.Settings.PublicRead || _startWithWindowsField != _startWithWindows;
        ApplySettingsCommand.RaiseCanExecuteChanged();
    }

    public bool SettingsDirty { get => _settingsDirty; private set => Set(ref _settingsDirty, value); }
    private bool _settingsDirty;

    public string? SettingsErrors { get => _settingsErrors; private set => Set(ref _settingsErrors, value); }
    private string? _settingsErrors;

    public bool PublicRead { get => _publicRead; set { if (Set(ref _publicRead, value)) Edited(); } }
    private bool _publicRead;

    // ─────────────────────────── Start with Windows ───────────────────────────

    /// <summary>
    /// What Windows does: the tray menu's tick, and set from it at once. The
    /// host's property touches the registry, so both reading and writing it
    /// happen off the UI thread; this is the last value read back.
    /// </summary>
    public bool StartWithWindows
    {
        get => _startWithWindows;
        set
        {
            if (value == _startWithWindows)
                return;
            var fieldFollows = _startWithWindowsField == _startWithWindows;
            _startWithWindows = value;
            Raise();
            if (fieldFollows)
                FollowStartWithWindows();
            _ = ApplyStartWithWindowsAsync(value);
        }
    }
    private bool _startWithWindows;

    /// <summary>The window's checkbox: a form field, applied by Apply with the rest.</summary>
    public bool StartWithWindowsField { get => _startWithWindowsField; set { if (Set(ref _startWithWindowsField, value)) Edited(); } }
    private bool _startWithWindowsField;

    /// <summary>The checkbox takes Windows' value, as a reload, not an edit.</summary>
    private void FollowStartWithWindows()
    {
        _loading = true;
        try { StartWithWindowsField = _startWithWindows; }
        finally { _loading = false; }
        UpdateDirty();
    }

    public string? StartWithWindowsError { get => _startWithWindowsError; private set => Set(ref _startWithWindowsError, value); }
    private string? _startWithWindowsError;

    private async Task ApplyStartWithWindowsAsync(bool value)
    {
        StartWithWindowsError = null;
        try
        {
            await Task.Run(() => _host.StartWithWindows = value);
        }
        catch (Exception ex)
        {
            Log.Write($"[ui] couldn't turn start with Windows {OnOff(value)}: {ex.GetType().Name}: {ex.Message}");
            StartWithWindowsError = $"Couldn't change this: {ex.Message}";
        }

        // Read back rather than trusting the click, so what the checkbox shows is
        // what Windows will actually do at the next sign-in. A change that
        // didn't take and didn't throw is the kind of failure that
        // otherwise goes unnoticed until the morning Issun isn't running.
        if (await ReadStartWithWindowsAsync() is { } actual && actual != value && StartWithWindowsError is null)
        {
            Log.Write($"[ui] start with Windows is still {OnOff(actual)} after turning it {OnOff(value)}");
            StartWithWindowsError = $"Windows still has this {OnOff(actual)}. The log might say why.";
        }
    }

    /// <summary>
    /// Reads it again, because the setup window changes it through the host, and this
    /// view model, made before setup ran, would otherwise go on showing the
    /// first reading, in the checkbox and the tray menu's tick both. Seen on
    /// Nov 12, 2026: setup's Yes, then an unticked Start with Windows in the
    /// tray menu.
    /// </summary>
    public void RefreshStartWithWindows() => _ = ReadStartWithWindowsAsync();

    private async Task<bool?> ReadStartWithWindowsAsync()
    {
        try
        {
            var actual = await Task.Run(() => _host.StartWithWindows);
            // The checkbox follows what Windows does, unless it's been edited.
            var fieldFollows = _startWithWindowsField == _startWithWindows;
            Set(ref _startWithWindows, actual, nameof(StartWithWindows));
            if (fieldFollows)
                FollowStartWithWindows();
            else
                UpdateDirty();
            return actual;
        }
        catch (Exception ex)
        {
            Log.Write($"[ui] couldn't read whether Issun starts with Windows: {ex.GetType().Name}: {ex.Message}");
            return null;
        }
    }

    private static string OnOff(bool value) => value ? "on" : "off";
}
