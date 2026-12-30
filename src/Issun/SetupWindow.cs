using Issun.Presentation;
using Issun.ViewModels;
using Issun.Views;
using Microsoft.UI.Xaml;

namespace Issun;

/// <summary>
/// The setup window. Opens by itself on a first run, and from the main
/// window's Setup row after that. Closing it, by Cancel, Finish, Escape or the
/// title bar, leaves everything it already applied in place. Every page
/// applies what the person does on it as they do it, so there is nothing to
/// roll back. A first run's own Yes for startup isn't applied before Finish
/// or Skip.
/// </summary>
public sealed class SetupWindow : Window
{
    /// <summary>
    /// The inside's size in view pixels, which Microsoft's wizard guidance
    /// sizes so that every page shows without scrolling, at one size
    /// throughout (design library, microsoft/windows-setup-wizards). Connect
    /// your relay, the tallest page, needs 866.4 with the command area under
    /// it, measured in a --screenshot render at 600 wide on Dec 24, 2026.
    /// That's rounded up to a multiple of 20, as the winui-design skill sizes
    /// a window to its content. It was 800 until Dec 26, 2026, from before the
    /// page got its Port card, so Port was cut off. On a screen too short for
    /// it, WindowFit makes the window shorter and the page scrolls. 600
    /// wide, as before, and as --screenshot renders the pages. At least 560
    /// wide, so the four buttons fit at Microsoft's 120 minimum, 8 apart,
    /// inside the page's 24 margins. No theme resource gives a window's
    /// size, so these are typed.
    /// </summary>
    public const double ClientWidth = 600, ClientHeight = 880, MinClientWidth = 560, MinClientHeight = 480;

    private readonly SetupViewModel _vm;

    public SetupWindow(SetupViewModel vm)
    {
        _vm = vm;
        var view = new SetupView(vm);
        view.Loaded += (_, _) => view.TakeFocus();
        Content = view;
        WindowFit.Prepare(this, "Set up Issun", ClientWidth, ClientHeight, MinClientWidth, MinClientHeight, "setup");
        vm.CloseRequested += Close;
        Closed += (_, _) =>
        {
            _vm.CloseRequested -= Close;
            _vm.Dispose();
        };
    }
}
