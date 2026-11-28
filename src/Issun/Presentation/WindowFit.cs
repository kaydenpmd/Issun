using Issun.Core;
using Issun.Platform;
using Microsoft.UI;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;
using WinRT.Interop;

namespace Issun.Presentation;

/// <summary>
/// What every Issun window gets: the icon, Mica, a size in view pixels with a
/// minimum, centred on its screen, and shrunk to fit a screen too small for it.
///
/// The sizes are the window's inside, the client area the content gets, and
/// Windows adds its own title bar and borders around it at whatever size they
/// have at that scale, read from the window. Until 27 Nov 2026 they were the
/// outside, frame included, so each window's content got about 15 by 38 view
/// pixels less than its numbers, and the renders (Screenshot) were 15 wider
/// than the real window.
///
/// The shrinking is from the WPF build. The main window asks for 820 tall,
/// and on a screen with less room than that (a 1366 x 768 laptop has about
/// 728 above the taskbar) it was centred anyway, so its title bar was above
/// the top edge where it couldn't be dragged. Seen in Windows Sandbox on
/// 12 Nov 2026, 820 tall in a 775 work area, top at -23.
/// </summary>
public static class WindowFit
{
    public static void Prepare(Window window, string title, double width, double height, double minWidth, double minHeight, string name)
    {
        window.Title = title;
        // No background in the views, so Mica shows through, and the cards are
        // drawn as layers over it, as in Windows 11 Settings.
        window.SystemBackdrop = new MicaBackdrop();
        var hwnd = WindowNative.GetWindowHandle(window);
        var appWindow = window.AppWindow;

        // Both icons at this window's DPI: the big one is the taskbar's and
        // Alt+Tab's, the small one the title bar's. One icon for both, as
        // AppWindow.SetIcon takes, left the taskbar a 32 px one at 150%.
        int bigSize = Native.IconSize(hwnd, Native.SM_CXICON), smallSize = Native.IconSize(hwnd, Native.SM_CXSMICON);
        nint big = Native.LoadAppIcon(bigSize), small = Native.LoadAppIcon(smallSize);
        if (big != 0 && small != 0)
        {
            Native.SendMessageW(hwnd, Native.WM_SETICON, Native.ICON_BIG, big);
            Native.SendMessageW(hwnd, Native.WM_SETICON, Native.ICON_SMALL, small);
            Log.Write($"[ui] {name} window: icons {bigSize} and {smallSize} px at {Native.GetDpiForWindow(hwnd)} dpi");
        }
        else
            Log.Write($"[ui] {name} window: the icon is missing from the build");

        // The title bar follows the app's theme, so --theme dark draws a dark
        // one on a light Windows.
        appWindow.TitleBar.PreferredTheme = TitleBarTheme.UseDefaultAppMode;

        var dpi = Native.GetDpiForWindow(hwnd);
        var scale = dpi / 96.0;
        // Windows' title bar and borders, in pixels: the window's outside less
        // its inside.
        int frameWidth = appWindow.Size.Width - appWindow.ClientSize.Width, frameHeight = appWindow.Size.Height - appWindow.ClientSize.Height;
        var area = DisplayArea.GetFromWindowId(appWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        double areaWidth = area.Width / scale, areaHeight = area.Height / scale;
        // The most inside the work area leaves room for.
        double roomWidth = areaWidth - frameWidth / scale, roomHeight = areaHeight - frameHeight / scale;
        if (height > roomHeight || width > roomWidth)
        {
            var asked = $"{width:0}x{height:0}";
            minHeight = Math.Min(minHeight, roomHeight);
            minWidth = Math.Min(minWidth, roomWidth);
            height = Math.Min(height, roomHeight);
            width = Math.Min(width, roomWidth);
            Log.Write($"[ui] {name} window shrunk from {asked} to {width:0}x{height:0} to fit a {areaWidth:0}x{areaHeight:0} work area");
        }
        // The presenter's minimum is for the whole window, frame included.
        if (appWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.PreferredMinimumWidth = (int)Math.Round(minWidth * scale) + frameWidth;
            presenter.PreferredMinimumHeight = (int)Math.Round(minHeight * scale) + frameHeight;
        }
        int w = (int)Math.Round(width * scale) + frameWidth, h = (int)Math.Round(height * scale) + frameHeight;
        // Centred on the screen, as WPF's CenterScreen put it.
        appWindow.MoveAndResize(new RectInt32(area.X + (area.Width - w) / 2, area.Y + (area.Height - h) / 2, w, h));
        Log.Write($"[ui] {name} window: {width:0}x{height:0} epx inside, at least {minWidth:0}x{minHeight:0} epx, and {w}x{h} px with Windows' {frameWidth}x{frameHeight} px frame at {dpi} dpi");
    }

    /// <summary>Visible and not minimised: when the clock-driven text is worth ticking.</summary>
    public static bool IsShowing(Window window) =>
        window.AppWindow.IsVisible && window.AppWindow.Presenter is not OverlappedPresenter { State: OverlappedPresenterState.Minimized };

    /// <summary>Brings a window forward, restoring it if minimised.</summary>
    public static void Bring(Window window)
    {
        if (window.AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } p)
            p.Restore();
        window.AppWindow.Show();
        window.Activate();
    }
}
