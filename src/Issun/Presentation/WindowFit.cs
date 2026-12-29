using System.Globalization;
using System.Runtime.InteropServices;
using Issun.Core;
using Issun.Platform;
using Microsoft.UI;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.Graphics;
using WinRT.Interop;

namespace Issun.Presentation;

/// <summary>
/// What every Issun window gets: the icon, Mica, a title bar in its content's
/// theme, a size in view pixels with a minimum, the place it was left at or
/// else the middle of its screen, and shrunk to fit a screen too small for
/// it. Called once the window has its content.
///
/// The sizes are the window's inside, the client area the content gets, and
/// Windows adds its own title bar and borders around it at whatever size they
/// have at that scale. Until Nov 27, 2026, they were the outside, frame
/// included, so each window's content got about 15 by 38 view pixels less
/// than its numbers, and the renders (Screenshot) were 15 wider than the real
/// window.
///
/// The shrinking is from the WPF build. The main window asks for 820 tall,
/// and on a screen with less room than that (a 1366 x 768 laptop has about
/// 728 above the taskbar) it was centered anyway, so its title bar was above
/// the top edge where it couldn't be dragged. Seen in Windows Sandbox on
/// Nov 12, 2026, 820 tall in a 775 work area, top at -23.
///
/// The smallest size and the icons follow the display's scale. Windows asks
/// for the smallest size whenever the window's size may change
/// (WM_GETMINMAXINFO), and the answer is worked out for the scale the window
/// has at that moment, as Windows Terminal and Files do. The presenter's
/// PreferredMinimumWidth and PreferredMinimumHeight are pixels that are set
/// once, so a window made at 150% kept that smallest size at 100%, where it
/// nearly filled the screen. WinUI's own Window.MinWidth and MinHeight follow
/// the scale and can take this over once they're out of preview.
/// </summary>
public static class WindowFit
{
    /// <summary>What a prepared window keeps for as long as it lives.</summary>
    private sealed class Fitted(string name, double minWidth, double minHeight)
    {
        public string Name => name;

        /// <summary>The smallest inside, in view pixels.</summary>
        public double MinWidth => minWidth;

        public double MinHeight => minHeight;

        /// <summary>Where the window last was while it was neither maximized nor minimized.</summary>
        public WindowPlacement? Normal { get; set; }

        /// <summary>Whether the window was maximized the last time it wasn't minimized.</summary>
        public bool Maximized { get; set; }
    }

    private static readonly Dictionary<nint, Fitted> Fittings = [];

    // Kept for the process, because Windows calls it while any window is subclassed.
    private static readonly Native.SubclassProc Subclass = OnMessage;

    // One pair for each scale, kept for the process. The windows' class points
    // at the pair that was set last, so a pair can't go with the window that
    // loaded it.
    private static readonly Dictionary<uint, (nint Big, nint Small)> Icons = [];

    /// <param name="place">Where the window was left, to open it there again. Null centers it.</param>
    public static void Prepare(
        Window window, string title, double width, double height, double minWidth, double minHeight, string name, WindowPlacement? place = null)
    {
        window.Title = title;
        // No background in the views, so Mica shows through, and the cards are
        // drawn as layers over it, as in Windows 11 Settings.
        window.SystemBackdrop = new MicaBackdrop();
        var hwnd = WindowNative.GetWindowHandle(window);
        var appWindow = window.AppWindow;
        SetIcons(hwnd, name);

        // The caption buttons take the theme the window's content resolved,
        // which --theme can set apart from Windows' own mode, as Microsoft's
        // Title bar page asks ("Keep caption buttons consistent with the app
        // theme", updated Dec 14, 2026). UseDefaultAppMode follows Windows'
        // default app mode alone (HISTORY.md, Dec 22, 2026). WinUI may raise
        // ActualThemeChanged on content whose window has closed, so the
        // handler goes with the window, as MicaBackdrop's does.
        var root = (FrameworkElement)window.Content;
        void MatchTitleBar()
        {
            var theme = root.ActualTheme == ElementTheme.Dark ? TitleBarTheme.Dark : TitleBarTheme.Light;
            appWindow.TitleBar.PreferredTheme = theme;
            Log.Write($"[ui] {name} window: title bar {theme}, the theme of its content");
        }
        MatchTitleBar();
        TypedEventHandler<FrameworkElement, object> follow = (_, _) => MatchTitleBar();
        root.ActualThemeChanged += follow;
        window.Closed += (_, _) => root.ActualThemeChanged -= follow;

        var fitted = new Fitted(name, minWidth, minHeight);
        Fittings[hwnd] = fitted;
        if (!Native.SetWindowSubclass(hwnd, Subclass, 1, 0))
            Log.Write($"[ui] {name} window: couldn't watch its messages, so it has no smallest size and its icons won't follow the scale");
        appWindow.Changed += (sender, e) =>
        {
            // A minimized window keeps the place and the state it had, because
            // that's what Windows brings it back to.
            if (!(e.DidPositionChange || e.DidSizeChange)
                || sender.Presenter is not OverlappedPresenter { State: not OverlappedPresenterState.Minimized } presenter)
                return;
            fitted.Maximized = presenter.State == OverlappedPresenterState.Maximized;
            var now = Native.GetDpiForWindow(hwnd);
            if (!fitted.Maximized && now != 0)
            {
                fitted.Normal = new WindowPlacement(
                    sender.Position.X, sender.Position.Y, sender.ClientSize.Width * 96.0 / now, sender.ClientSize.Height * 96.0 / now);
            }
        };

        var back = false;
        try
        {
            back = place is not null && PutBack(appWindow, hwnd, place, name);
        }
        catch (Exception ex) when (ex is COMException or ArgumentException)
        {
            // A place from window.json must never keep the window from opening.
            Log.Write($"[ui] {name} window: couldn't go back to the place it was left at ({ex.Message})");
        }
        if (!back)
            Center(appWindow, hwnd, width, height, name);

        var dpi = Native.GetDpiForWindow(hwnd);
        var frame = Frame(hwnd, dpi);
        var size = appWindow.Size;
        Log.Write($"[ui] {name} window: {(size.Width - frame.Width) * 96.0 / dpi:0}x{(size.Height - frame.Height) * 96.0 / dpi:0} epx inside, at least {minWidth:0}x{minHeight:0} epx, and {size.Width}x{size.Height} px with Windows' {frame.Width}x{frame.Height} px frame at {dpi} dpi");
        // The smallest size trusts the frame that the window's style gives. If
        // the window ever measures another, the log says so.
        var measured = (Width: size.Width - appWindow.ClientSize.Width, Height: size.Height - appWindow.ClientSize.Height);
        if (measured != frame)
            Log.Write($"[ui] {name} window: its frame measures {measured.Width}x{measured.Height} px, and its style gives {frame.Width}x{frame.Height} px");
    }

    /// <summary>
    /// Where a prepared window is, to open it there the next time: the place
    /// it last had while it was neither maximized nor minimized, and whether
    /// it's maximized, or minimized from maximized. Null until it has had such
    /// a place.
    /// </summary>
    public static WindowPlacement? Placement(Window window) =>
        Fittings.TryGetValue(WindowNative.GetWindowHandle(window), out var fitted) && fitted.Normal is { } normal
            ? normal with { Maximized = fitted.Maximized }
            : null;

    /// <summary>Brings a window forward, restoring it if minimized.</summary>
    public static void Bring(Window window)
    {
        if (window.AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } p)
            p.Restore();
        window.AppWindow.Show();
        window.Activate();
    }

    /// <summary>
    /// Both icons at the window's scale: the big one is the taskbar's and
    /// Alt+Tab's, the small one the title bar's. One icon for both, as
    /// AppWindow.SetIcon takes, left the taskbar a 32 px one at 150%. They go
    /// on the window's class too. The taskbar gets a new window's icon by
    /// sending it WM_GETICON, and reads the class's when the window's thread
    /// is too busy starting to answer. WinUI's class has none, so after a slow
    /// start the button kept Windows' default picture (HISTORY.md,
    /// Dec 23, 2026).
    /// </summary>
    private static void SetIcons(nint hwnd, string name)
    {
        var dpi = Native.GetDpiForWindow(hwnd);
        int bigSize = Native.IconSize(dpi, Native.SM_CXICON), smallSize = Native.IconSize(dpi, Native.SM_CXSMICON);
        if (!Icons.TryGetValue(dpi, out var icons))
        {
            icons = (Native.LoadAppIcon(bigSize), Native.LoadAppIcon(smallSize));
            if (icons.Big == 0 || icons.Small == 0)
            {
                Log.Write($"[ui] {name} window: the icon is missing from the build");
                return;
            }
            Icons[dpi] = icons;
        }
        Native.SendMessageW(hwnd, Native.WM_SETICON, Native.ICON_BIG, icons.Big);
        Native.SendMessageW(hwnd, Native.WM_SETICON, Native.ICON_SMALL, icons.Small);
        Native.SetClassLongPtr(hwnd, Native.GCLP_HICON, icons.Big);
        Native.SetClassLongPtr(hwnd, Native.GCLP_HICONSM, icons.Small);
        Log.Write($"[ui] {name} window: icons {bigSize} and {smallSize} px at {dpi} dpi");
    }

    /// <summary>Windows' title bar and borders around a window's inside, in pixels at a scale.</summary>
    private static (int Width, int Height) Frame(nint hwnd, uint dpi)
    {
        var rect = new Native.RECT();
        Native.AdjustWindowRectExForDpi(
            ref rect, unchecked((uint)Native.GetWindowLongPtr(hwnd, Native.GWL_STYLE)), false,
            unchecked((uint)Native.GetWindowLongPtr(hwnd, Native.GWL_EXSTYLE)), dpi);
        return (rect.Right - rect.Left, rect.Bottom - rect.Top);
    }

    /// <summary>A window's outside in pixels for an inside in view pixels, at the scale the window has now.</summary>
    private static (int Width, int Height) Outside(nint hwnd, double width, double height)
    {
        var dpi = Native.GetDpiForWindow(hwnd);
        var frame = Frame(hwnd, dpi);
        return WindowPlacement.Outside(width, height, dpi, frame.Width, frame.Height);
    }

    /// <summary>The window at its size in the middle of its screen, as WPF's CenterScreen put it, and smaller on a screen with less room.</summary>
    private static void Center(AppWindow appWindow, nint hwnd, double width, double height, string name)
    {
        var area = DisplayArea.GetFromWindowId(appWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        var dpi = Native.GetDpiForWindow(hwnd);
        var frame = Frame(hwnd, dpi);
        var (w, h) = WindowPlacement.Outside(width, height, dpi, frame.Width, frame.Height);
        var fit = WindowPlacement.Into(
            area.X + (area.Width - w) / 2, area.Y + (area.Height - h) / 2, w, h, area.X, area.Y, area.Width, area.Height);
        if (fit.Width < w || fit.Height < h)
        {
            var scale = dpi / 96.0;
            Log.Write($"[ui] {name} window shrunk from {width:0}x{height:0} to {(fit.Width - frame.Width) / scale:0}x{(fit.Height - frame.Height) / scale:0} to fit a {area.Width / scale:0}x{area.Height / scale:0} work area");
        }
        appWindow.MoveAndResize(new RectInt32(fit.X, fit.Y, fit.Width, fit.Height));
    }

    /// <summary>
    /// Puts the window back where it was left, and says whether that place
    /// is still on a display. The window goes to the place's display first
    /// and takes its size from the scale it has there, because a move to a
    /// display with another scale makes Windows resize it. On a display with
    /// less room than before, it moves and shrinks only as far as it must to
    /// be all in view.
    /// </summary>
    private static bool PutBack(AppWindow appWindow, nint hwnd, WindowPlacement place, string name)
    {
        var (w, h) = Outside(hwnd, place.Width, place.Height);
        if (DisplayArea.GetFromRect(new RectInt32(place.X, place.Y, w, h), DisplayAreaFallback.None) is not { } display)
        {
            Log.Write(string.Create(CultureInfo.InvariantCulture, $"[ui] {name} window: the place it was left at, {place.X},{place.Y}, isn't on a display now"));
            return false;
        }
        var area = display.WorkArea;
        var first = WindowPlacement.Into(place.X, place.Y, w, h, area.X, area.Y, area.Width, area.Height);
        appWindow.Move(new PointInt32(first.X, first.Y));

        var dpi = Native.GetDpiForWindow(hwnd);
        var frame = Frame(hwnd, dpi);
        (w, h) = WindowPlacement.Outside(place.Width, place.Height, dpi, frame.Width, frame.Height);
        // Windows' frame has an unseen border at the left, right and bottom,
        // half the frame's width each, which hangs over the screen's edge
        // when a window touches it. A window left there goes back there.
        var border = frame.Width / 2;
        var fit = WindowPlacement.Into(
            place.X, place.Y, w, h, area.X - border, area.Y, area.Width + 2 * border, area.Height + border);
        appWindow.MoveAndResize(new RectInt32(fit.X, fit.Y, fit.Width, fit.Height));
        if (place.Maximized && appWindow.Presenter is OverlappedPresenter presenter)
            presenter.Maximize();
        Log.Write(string.Create(CultureInfo.InvariantCulture, $"[ui] {name} window: back where it was left, at {fit.X},{fit.Y}{(place.Maximized ? ", maximized" : "")}"));
        return true;
    }

    private static nint OnMessage(nint hwnd, uint msg, nint wParam, nint lParam, nuint id, nuint data)
    {
        if (msg == Native.WM_NCDESTROY)
        {
            Native.RemoveWindowSubclass(hwnd, Subclass, id);
            Fittings.Remove(hwnd);
            return Native.DefSubclassProc(hwnd, msg, wParam, lParam);
        }
        var result = Native.DefSubclassProc(hwnd, msg, wParam, lParam);
        if (msg is not (Native.WM_GETMINMAXINFO or Native.WM_DPICHANGED) || !Fittings.TryGetValue(hwnd, out var fitted))
            return result;
        if (msg == Native.WM_GETMINMAXINFO)
        {
            var (w, h) = Outside(hwnd, fitted.MinWidth, fitted.MinHeight);
            // Never more than the screen has room for, so that a window on a
            // small screen can still be made to fit it.
            var monitor = new Native.MONITORINFO { cbSize = (uint)Marshal.SizeOf<Native.MONITORINFO>() };
            if (Native.GetMonitorInfoW(Native.MonitorFromWindow(hwnd, Native.MONITOR_DEFAULTTONEAREST), ref monitor))
            {
                w = Math.Min(w, monitor.rcWork.Right - monitor.rcWork.Left);
                h = Math.Min(h, monitor.rcWork.Bottom - monitor.rcWork.Top);
            }
            // ptMinTrackSize, the fourth of MINMAXINFO's five points.
            Marshal.WriteInt32(lParam, 24, w);
            Marshal.WriteInt32(lParam, 28, h);
        }
        else
        {
            SetIcons(hwnd, fitted.Name);
        }
        return result;
    }
}
