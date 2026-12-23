using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Issun.Core;
using Windows.ApplicationModel.DataTransfer;

namespace Issun.Platform;

/// <summary>The few things the window asks of Windows itself: the clipboard, a browser, Explorer, a message box.</summary>
public static class DesktopShell
{
    /// <summary>
    /// Copies text, retrying briefly. The clipboard is a shared lock, and
    /// another program holding it for a moment (a clipboard manager, a remote
    /// desktop session) makes a single attempt fail with CLIPBRD_E_CANT_OPEN.
    /// Returns false, and logs why, when it still can't; the caller then
    /// says so instead of letting the person paste something stale into Ammy.
    /// The text stays out of clipboard history and the cloud clipboard,
    /// because the key is a secret and the endpoint and the log name the
    /// tailnet. Tuner's MainView.CopyAsync does the same, kept in step by hand.
    /// Must be called on the UI thread.
    /// </summary>
    public static async Task<bool> CopyAsync(string text, string what)
    {
        var options = new ClipboardContentOptions { IsAllowedInHistory = false, IsRoamable = false };
        for (var attempt = 1; ; attempt++)
        {
            string trouble;
            try
            {
                var package = new DataPackage();
                package.SetText(text);
                if (Clipboard.SetContentWithOptions(package, options))
                {
                    // Flush leaves the text on the clipboard after Issun exits,
                    // rather than rendering it on demand from a process that's gone.
                    Clipboard.Flush();
                    return true;
                }
                trouble = "Windows didn't take it";
            }
            catch (ExternalException ex)
            {
                trouble = $"the clipboard is busy ({ex.Message})";
            }
            if (attempt == 5)
            {
                Log.Write($"[ui] couldn't copy the {what:public}: {trouble}");
                return false;
            }
            await Task.Delay(60 * attempt);
        }
    }

    /// <summary>Opens an http(s) link in the default browser. Anything else is refused and logged.</summary>
    public static void OpenLink(Uri uri)
    {
        if (uri.Scheme is not ("http" or "https"))
        {
            Log.Write($"[ui] not opening a {uri.Scheme}: link");
            return;
        }
        Start(uri.AbsoluteUri, "the link");
    }

    /// <summary>Opens a folder in Explorer, creating it first so the click never ends in "can't find".</summary>
    public static void OpenFolder(string path)
    {
        try
        {
            Directory.CreateDirectory(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Write($"[ui] couldn't create {path}: {ex:message}");
            return;
        }
        Start(path, "the folder");
    }

    // Off the UI thread, because ShellExecute can stall for seconds on a cold Explorer
    // or a browser that is still starting.
    private static void Start(string target, string what) => Task.Run(() =>
    {
        try
        {
            using var _ = Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Log.Write($"[ui] couldn't open {what:public} ({target}): {ex:message}");
        }
    });

    public enum Icon : uint { None = 0, Error = Native.MB_ICONERROR, Warning = Native.MB_ICONWARNING, Information = Native.MB_ICONINFORMATION, Question = Native.MB_ICONQUESTION }

    /// <summary>Windows' message box with OK: what WPF's MessageBox.Show drew, through the same user32 call.</summary>
    public static void Message(string text, string caption, Icon icon) =>
        Native.MessageBoxW(0, text, caption, Native.MB_OK | (uint)icon);
}
