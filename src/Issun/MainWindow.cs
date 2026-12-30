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

    /// <param name="place">Where the window was left the last time, or null.</param>
    public MainWindow(MainViewModel vm, WindowPlacement? place)
    {
        var view = new MainView(vm);
        view.Loaded += (_, _) => view.TakeFocus();
        Content = view;
        // At least 480 tall inside, as PowerToys Settings and Dev Home have,
        // so that the window fits a quarter of a 1920x1080 screen at 100%.
        // The page scrolls.
        WindowFit.Prepare(this, "Issun", ClientWidth, 820, 520, 480, "main", place);
    }
}
