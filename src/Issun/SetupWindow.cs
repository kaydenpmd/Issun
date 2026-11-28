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
    /// your source, the tallest page, needs about 768 with the buttons under
    /// it (measured from Windows Sandbox's captures of 16 Nov 2026, where the
    /// window was 600 by 600 outside and the page scrolled). That's rounded up
    /// to 20, as the winui-design skill sizes a window to its content. 600
    /// wide, as before, and as --screenshot renders the pages. At least 560
    /// wide, so the four buttons fit at Microsoft's 120 minimum, 8 apart,
    /// inside the page's 24 margins. No theme resource gives a window's
    /// size, so these are typed.
    /// </summary>
    public const double ClientWidth = 600, ClientHeight = 780, MinClientWidth = 560, MinClientHeight = 480;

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
