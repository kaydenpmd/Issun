using Issun.Core.Tests.Platform;
using Issun.Presentation;
using Issun.Startup;

namespace Issun.Core.Tests.Startup;

public class UiStateTests
{
    [Fact]
    public void The_main_windows_place_is_kept_between_runs()
    {
        using var dir = new TempFolder();
        var place = new WindowPlacement(-1200, 80, 559.3333333333334, 700.25, Maximized: true);
        using var log = Log.Capture();

        UiState.Load(dir.Path).SaveMainWindow(place);

        Assert.Equal(place, UiState.Load(dir.Path).MainWindow);
        Assert.Equal(["[ui] the main window's place is kept for the next start: -1200,80, 559x700 epx inside, maximized"], log.Lines);
    }

    [Fact]
    public void A_file_from_before_the_place_was_kept_still_loads()
    {
        using var dir = new TempFolder();
        File.WriteAllText(dir.File("window.json"), """{"TrayHintShown":true,"SetupShown":true}""");

        var state = UiState.Load(dir.Path);

        Assert.True(state.TrayHintShown);
        Assert.True(state.SetupShown);
        Assert.Null(state.MainWindow);
    }

    [Fact]
    public void Keeping_the_place_keeps_the_rest_and_the_same_place_isnt_written_again()
    {
        using var dir = new TempFolder();
        var state = UiState.Load(dir.Path);
        state.MarkTrayHintShown();
        state.SaveMainWindow(new WindowPlacement(1, 2, 560, 820));
        var written = File.GetLastWriteTimeUtc(dir.File("window.json"));
        using var log = Log.Capture();

        state.SaveMainWindow(new WindowPlacement(1, 2, 560, 820));

        Assert.Equal(written, File.GetLastWriteTimeUtc(dir.File("window.json")));
        Assert.Empty(log.Lines);
        Assert.True(UiState.Load(dir.Path).TrayHintShown);
    }
}
