using Issun.Presentation;
using Issun.ViewModels;
using Issun.Views;
using Microsoft.UI.Xaml;

namespace Issun;

/// <summary>
/// The setup window. Opens by itself on a first run, and from the main
/// window's Setup row after that. Closing it, by Cancel, Finish, Escape or the
/// title bar, leaves everything it already applied in place. Every page
/// applies as it goes, so there is nothing to roll back.
/// </summary>
public sealed class SetupWindow : Window
{
    /// <summary>
    /// The inside's size in view pixels, which Microsoft's wizard guidance
    /// sizes so that every page shows without scrolling, at one size
    /// throughout (design library, microsoft/windows-setup-wizards). Connect
    /// your source, the tallest page, needs about 795 with the command area
    /// under it: a --screenshot render at 600 wide came out 794.4 tall on
    /// Nov 28, 2026, once the command area had its line and ContentDialog's
    /// 24 above and below the buttons (768 with the buttons alone, measured
    /// from Windows Sandbox's captures of Nov 16, 2026). That's rounded up to
    /// 20, as the winui-design skill sizes a window to its content. 600
    /// wide, as before, and as --screenshot renders the pages. At least 560
    /// wide, so the four buttons fit at Microsoft's 120 minimum, 8 apart,
    /// inside the page's 24 margins. No theme resource gives a window's
    /// size, so these are typed.
    /// </summary>
    public const double ClientWidth = 600, ClientHeight = 800, MinClientWidth = 560, MinClientHeight = 480;

    private readonly SetupViewModel _vm;

    public SetupWindow(SetupViewModel vm)
    {
        _vm = vm;
        Content = new SetupView(vm);
        WindowFit.Prepare(this, "Set up Issun", ClientWidth, ClientHeight, MinClientWidth, MinClientHeight, "setup");
        vm.CloseRequested += Close;
        AppWindow.Changed += (_, e) =>
        {
            if (e.DidVisibilityChange || e.DidPresenterChange)
                _vm.SetVisible(WindowFit.IsShowing(this));
        };
        Closed += (_, _) =>
        {
            _vm.CloseRequested -= Close;
            _vm.Dispose();
        };
    }
}
