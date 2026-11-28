using Issun.Presentation;
using Issun.ViewModels;
using Issun.Views;
using Microsoft.UI.Xaml;

namespace Issun;

/// <summary>
/// The window is only a frame for <see cref="MainView"/>. Closing it hides it
/// (App handles AppWindow.Closing); Issun keeps running in the tray.
/// </summary>
public sealed class MainWindow : Window
{
    /// <summary>The inside's width in view pixels, which --screenshot renders the window's content at too.</summary>
    public const double ClientWidth = 560;

    public MainWindow(MainViewModel vm)
    {
        Content = new MainView(vm);
        WindowFit.Prepare(this, "Issun", ClientWidth, 820, 520, 640, "main");

        // The clock-driven text ("last push 12s ago") only ticks while the
        // window can be seen.
        AppWindow.Changed += (_, e) =>
        {
            if (e.DidVisibilityChange || e.DidPresenterChange || e.DidSizeChange)
                vm.SetWindowVisible(WindowFit.IsShowing(this));
        };
    }
}
