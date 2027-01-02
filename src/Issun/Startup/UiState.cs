using System.IO;
using System.Text.Json;
using Issun.Core;
using Issun.Presentation;

namespace Issun.Startup;

/// <summary>
/// What the window remembers about itself between runs, not a setting, so
/// not in settings.json: whether Issun has already explained that closing the
/// window leaves it running in the tray, whether the setup window has opened
/// by itself once, where the main window was left, and whether the list under
/// Status was opened or closed. The first two happen once, ever. Autostart
/// means the window is opened and closed a lot, and either one each time would
/// be nagging.
///
/// Kept in the host's DataFolder, which for --demo is a temp folder, so a demo
/// never writes into the real one.
/// </summary>
public sealed class UiState
{
    private sealed record Data(bool TrayHintShown, bool SetupShown = false, WindowPlacement? MainWindow = null, bool? SourcesExpanded = null);

    private readonly string _path;
    private Data _data;

    private UiState(string path, Data data)
    {
        _path = path;
        _data = data;
    }

    public bool TrayHintShown => _data.TrayHintShown;

    public bool SetupShown => _data.SetupShown;

    /// <summary>Where the main window was when it was last hidden or Issun quit. Null before that.</summary>
    public WindowPlacement? MainWindow => _data.MainWindow;

    /// <summary>Whether the list under Status is open, once someone has opened or closed it. Null before that.</summary>
    public bool? SourcesExpanded => _data.SourcesExpanded;

    public static UiState Load(string folder)
    {
        var path = Path.Combine(folder, "window.json");
        try
        {
            if (File.Exists(path) && JsonSerializer.Deserialize<Data>(File.ReadAllText(path)) is { } data)
                return new UiState(path, data);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // Worst case the tray hint is shown a second time; not worth more than a line.
            Log.Write($"[ui] couldn't read {path} ({ex:message}); starting from defaults");
        }
        return new UiState(path, new Data(false));
    }

    public void MarkTrayHintShown() => Save(_data with { TrayHintShown = true });

    public void MarkSetupShown() => Save(_data with { SetupShown = true });

    /// <summary>Keeps the main window's place for the next start. A place that's already kept isn't written again.</summary>
    public void SaveMainWindow(WindowPlacement place)
    {
        if (place == _data.MainWindow)
            return;
        Save(_data with { MainWindow = place });
        Log.Write($"[ui] the main window's place is kept for the next start: {place.X},{place.Y}, {place.Width:0}x{place.Height:0} epx inside{(place.Maximized ? ", maximized" : ""):public}");
    }

    public void SaveSourcesExpanded(bool expanded) => Save(_data with { SourcesExpanded = expanded });

    private void Save(Data data)
    {
        _data = data;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path, JsonSerializer.Serialize(_data));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Write($"[ui] couldn't save {_path} ({ex:message})");
        }
    }
}
