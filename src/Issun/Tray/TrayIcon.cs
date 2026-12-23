using System.ComponentModel;
using System.Runtime.InteropServices;
using Issun.Core;
using Issun.ViewModels;
using static Issun.Platform.Native;

namespace Issun.Tray;

/// <summary>Why Windows stops Issun: shutting down, signing out, or closing Issun alone while the session goes on.</summary>
public enum SessionEnd { ShutDown, SignOut, CloseApp }

/// <summary>
/// Issun's notification-area icon: tooltip with the current track, left-click
/// to open, and a menu with Open, Start with Windows and Quit.
///
/// WinUI 3 has no notification-area control, so this is Shell_NotifyIcon on a
/// hidden top-level window of its own, from the winui3-spike (its report,
/// question 2). Top-level rather than message-only, because the TaskbarCreated
/// broadcast that re-adds the icon after Explorer restarts only reaches
/// top-level windows, and so do WM_QUERYENDSESSION and WM_ENDSESSION, which
/// tell Issun that Windows is signing out, shutting down or closing Issun
/// (WPF's SessionEnding). The menu is a Win32 popup menu with the foreground-window
/// workaround that makes it close when you click elsewhere (KB135788), and it
/// follows dark mode, which the WPF build's WinForms menu didn't.
///
/// UI thread only, because WinUI's message loop pumps this window's messages too.
/// </summary>
public sealed class TrayIcon : IDisposable
{
    private const uint CallbackMessage = WM_USER + 77;
    private const uint IconId = 1;
    private const int CmdOpen = 1, CmdStartWithWindows = 2, CmdQuit = 3;
    private const string WindowClass = "IssunTray";

    private readonly MainViewModel _vm;
    private readonly WndProc _proc; // kept alive, because the window holds a pointer to it
    private readonly uint _taskbarCreated;
    private nint _icon;
    private int _iconSize;
    private readonly Action _open, _quit;
    private readonly Action<SessionEnd> _sessionEnding;
    private readonly nint _hwnd;
    private string _tip;
    private bool _disposed;

    /// <param name="sessionEnding">Windows is ending the session now, or closing Issun, and says why.</param>
    public TrayIcon(MainViewModel vm, Action open, Action quit, Action<SessionEnd> sessionEnding)
    {
        _vm = vm;
        _open = open;
        _quit = quit;
        _sessionEnding = sessionEnding;
        _proc = WindowProc;
        var inst = GetModuleHandleW(null);
        var wc = new WNDCLASSEXW
        {
            cbSize = (uint)Marshal.SizeOf<WNDCLASSEXW>(),
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_proc),
            hInstance = inst,
            lpszClassName = WindowClass,
        };
        if (RegisterClassExW(ref wc) == 0)
            Log.Write($"[ui] the tray icon's window class wasn't registered (error {Marshal.GetLastWin32Error()})");
        // No title, because a window named Issun would be found in place of the main one.
        _hwnd = CreateWindowExW(0, WindowClass, "", 0, 0, 0, 0, 0, 0, 0, inst, 0);
        if (_hwnd == 0)
            Log.Write($"[ui] the tray icon's window wasn't created (error {Marshal.GetLastWin32Error()})");
        _taskbarCreated = RegisterWindowMessageW("TaskbarCreated");

        // The frame nearest the small-icon size for the notification area's
        // scaling, rather than the 256 px one scaled down and blurred, and
        // again whenever that scaling changes (FitIcon).
        _iconSize = TrayIconSize(out _);
        _icon = LoadIcon(_iconSize);

        try
        {
            SetPreferredAppMode(1);
            FlushMenuThemes();
        }
        catch (Exception ex)
        {
            Log.Write($"[ui] the tray menu can't follow dark mode here: {ex:message}");
        }

        _tip = Clip(vm.TrayTooltip);
        Add();
        _vm.PropertyChanged += OnViewModelChanged;
    }

    /// <summary>
    /// SM_CXSMICON at the scale of the display the notification area is on.
    /// That's the primary display, where this hidden window sits too. The
    /// scale is read from the display, not from this window, because nothing
    /// says a window that's never shown is told when its scale changes.
    /// </summary>
    private int TrayIconSize(out uint dpi)
    {
        if (GetDpiForMonitor(MonitorFromWindow(_hwnd, MONITOR_DEFAULTTOPRIMARY), MDT_EFFECTIVE_DPI, out dpi, out _) != 0)
        {
            Log.Write($"[ui] couldn't read the scale of the notification area's display; using the tray window's");
            dpi = GetDpiForWindow(_hwnd);
        }
        return IconSize(dpi, SM_CXSMICON);
    }

    private static nint LoadIcon(int size)
    {
        var icon = LoadTrayIcon(size, out var framePx);
        if (icon != 0)
        {
            Log.Write($"[ui] tray icon {size} px, from its {framePx} px frame");
            return icon;
        }
        Log.Write($"[ui] the tray icon image is missing from the build; using the app icon");
        return LoadAppIcon(size);
    }

    /// <summary>
    /// Swaps in the frame made for the notification area's scale now, if it
    /// isn't the one shown, so the shell doesn't stretch a frame made for
    /// another scale. The owner moves between 150%, 100% and Remote Desktop
    /// while Issun runs, and Issun's CLAUDE.md says never to assume the
    /// display's scale. Which message a hidden window gets when the scale
    /// changes isn't known, so every likely one calls this, and so does a
    /// click on the icon.
    /// </summary>
    private void FitIcon(string after)
    {
        var size = TrayIconSize(out var dpi);
        if (size == _iconSize)
            return;
        Log.Write($"[ui] the notification area is at {dpi} dpi after {after:public}; the tray icon goes from {_iconSize} to {size} px");
        var old = _icon;
        _icon = LoadIcon(size);
        _iconSize = size;
        // A version 4 icon shows its standard tooltip only when the change asks
        // for it. Without NIF_SHOWTIP here, the icon had no text after a change
        // of scale until the next song (the lab of Dec 29, 2026).
        var d = Data(NIF_ICON | NIF_SHOWTIP);
        if (!Shell_NotifyIconW(NIM_MODIFY, ref d))
            Log.Write($"[ui] the tray icon couldn't be redrawn at its new size");
        if (old != 0)
            DestroyIcon(old);
    }

    private NOTIFYICONDATAW Data(uint flags) => new()
    {
        cbSize = (uint)Marshal.SizeOf<NOTIFYICONDATAW>(),
        hWnd = _hwnd,
        uID = IconId,
        uFlags = flags,
        uCallbackMessage = CallbackMessage,
        // Shell_NotifyIcon won't show an icon at all without an image, so a
        // missing one falls back to Windows' generic application icon.
        hIcon = _icon != 0 ? _icon : LoadImageW(0, 32512 /* IDI_APPLICATION */, 1, 0, 0, 0x8000 /* LR_SHARED */),
        szTip = _tip,
        szInfo = "",
        szInfoTitle = "",
        uVersion = 4,
    };

    private void Add()
    {
        var d = Data(NIF_MESSAGE | NIF_ICON | NIF_TIP | NIF_SHOWTIP);
        if (!Shell_NotifyIconW(NIM_ADD, ref d))
        {
            Log.Write($"[ui] the tray icon couldn't be added");
            return;
        }
        // Version 4: a click arrives as NIN_SELECT and the menu key as WM_CONTEXTMENU, with the point.
        if (!Shell_NotifyIconW(NIM_SETVERSION, ref d))
            Log.Write($"[ui] the tray icon didn't take version 4");
    }

    /// <summary>A notification from the tray icon. Used once, ever, to say that closing the window left Issun running. Selecting it opens Issun.</summary>
    public void ShowHint(string title, string text)
    {
        if (_disposed)
            return;
        // NIF_SHOWTIP, as in FitIcon, or the tooltip is gone after the notification.
        var d = Data(NIF_INFO | NIF_SHOWTIP);
        d.szInfoTitle = title.Length > 63 ? title[..63] : title;
        d.szInfo = text.Length > 255 ? text[..255] : text;
        d.dwInfoFlags = NIIF_NONE;
        if (!Shell_NotifyIconW(NIM_MODIFY, ref d))
            Log.Write($"[ui] couldn't show the tray notification");
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_disposed || e.PropertyName != nameof(MainViewModel.TrayTooltip))
            return;
        _tip = Clip(_vm.TrayTooltip);
        var d = Data(NIF_TIP | NIF_SHOWTIP);
        Shell_NotifyIconW(NIM_MODIFY, ref d);
    }

    // Presentation.TrayText already clips to the shell's 127 characters; this
    // is the second check, because the shell's buffer is 128 including the end.
    private static string Clip(string text) =>
        text.Length <= Presentation.TrayText.MaxLength ? text : Presentation.TrayText.Clip(text);

    private nint WindowProc(nint hwnd, uint msg, nint wParam, nint lParam)
    {
        try
        {
            if (msg == _taskbarCreated && _taskbarCreated != 0)
            {
                Log.Write($"[ui] Explorer restarted; adding the tray icon again");
                Add();
                FitIcon("Explorer restarted");
                return 0;
            }
            switch (msg)
            {
                case WM_DPICHANGED:
                    FitIcon("WM_DPICHANGED");
                    break;
                case WM_DISPLAYCHANGE:
                    FitIcon("WM_DISPLAYCHANGE");
                    break;
                case WM_SETTINGCHANGE:
                    FitIcon("WM_SETTINGCHANGE");
                    break;
                case CallbackMessage:
                    var ev = (uint)(lParam & 0xFFFF);
                    int x = (short)(wParam & 0xFFFF), y = (short)((wParam >> 16) & 0xFFFF);
                    // Only a click or the menu checks the icon's size, since
                    // every pointer move over the icon arrives here too.
                    if (ev is WM_CONTEXTMENU or NIN_SELECT or NIN_KEYSELECT)
                        FitIcon("a click on the icon");
                    if (ev == WM_CONTEXTMENU)
                        ShowMenu(x, y);
                    else if (ev is NIN_SELECT or NIN_KEYSELECT)
                        _open();
                    else if (ev == NIN_BALLOONUSERCLICK)
                    {
                        Log.Write($"[ui] the tray notification was selected; opening Issun");
                        _open();
                    }
                    return 0;
                // Microsoft's WM_QUERYENDSESSION page says to answer at once
                // and leave cleanup for WM_ENDSESSION, because another app or
                // the person can still cancel. Issun stopped here until Nov 27
                // 2026, so a canceled shutdown left it running with no tray
                // icon, no receiver and no presence (code review). An app that
                // answers yes always gets WM_ENDSESSION, whose wParam says
                // whether the session ends.
                case WM_QUERYENDSESSION:
                    Log.Write($"[ui] Windows asks before {Describe(Reason(lParam)):public}; Issun said yes and keeps running until Windows confirms");
                    return 1;
                case WM_ENDSESSION:
                    if (wParam == 0)
                        Log.Write($"[ui] Windows isn't {Describe(Reason(lParam)):public} after all; Issun keeps running");
                    else
                        _sessionEnding(Reason(lParam));
                    return 0;
            }
        }
        catch (Exception ex)
        {
            Log.Write($"[ui] tray icon error: {ex:type}");
        }
        return DefWindowProcW(hwnd, msg, wParam, lParam);
    }

    /// <summary>WM_QUERYENDSESSION's and WM_ENDSESSION's lParam: signing out, Windows closing Issun alone (ENDSESSION_CLOSEAPP, as an installer's Restart Manager does), or else shutting down.</summary>
    private static SessionEnd Reason(nint lParam) =>
        ((long)lParam & ENDSESSION_LOGOFF) != 0 ? SessionEnd.SignOut
        : ((long)lParam & ENDSESSION_CLOSEAPP) != 0 ? SessionEnd.CloseApp
        : SessionEnd.ShutDown;

    /// <summary>What Windows is doing, for the log: "[ui] Windows is shutting down; stopping".</summary>
    internal static string Describe(SessionEnd why) => why switch
    {
        SessionEnd.SignOut => "signing out",
        SessionEnd.CloseApp => "closing Issun",
        _ => "shutting down",
    };

    private void ShowMenu(int x, int y)
    {
        var menu = CreatePopupMenu();
        AppendMenuW(menu, MF_STRING, CmdOpen, "Open Issun");
        // Bold marks the item a left-click does, the Windows convention.
        SetMenuDefaultItem(menu, CmdOpen, 0);
        // A line between the command and the setting with a check mark, as
        // PowerToys' tray menu has between its groups.
        AppendMenuW(menu, MF_SEPARATOR, 0, null);
        // Read at the moment the menu opens, so the tick is never stale.
        var startsWithWindows = _vm.ReadStartWithWindows();
        AppendMenuW(menu, MF_STRING | (startsWithWindows ? MF_CHECKED : 0), CmdStartWithWindows, "Start with Windows");
        AppendMenuW(menu, MF_SEPARATOR, 0, null);
        AppendMenuW(menu, MF_STRING, CmdQuit, "Quit Issun");
        // Without this the menu stays open when you click elsewhere (KB135788).
        SetForegroundWindow(_hwnd);
        var cmd = TrackPopupMenuEx(menu, TPM_RIGHTBUTTON | TPM_RETURNCMD | TPM_BOTTOMALIGN, x, y, _hwnd, 0);
        PostMessageW(_hwnd, WM_NULL, 0, 0);
        DestroyMenu(menu);
        switch (cmd)
        {
            case CmdOpen:
                _open();
                break;
            case CmdStartWithWindows:
                _vm.ChangeStartWithWindows(!startsWithWindows, "tray menu");
                break;
            case CmdQuit:
                Log.Write($"[ui] tray menu: Quit Issun");
                _quit();
                break;
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _vm.PropertyChanged -= OnViewModelChanged;
        // Removed now, not when the pointer next passes over the leftover icon.
        var d = Data(0);
        Shell_NotifyIconW(NIM_DELETE, ref d);
        DestroyWindow(_hwnd);
        if (_icon != 0)
            DestroyIcon(_icon);
    }
}
