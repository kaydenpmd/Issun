using Issun.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Issun.Views;

/// <summary>
/// A window's first focus. WinUI focuses the first control of a window that
/// draws its own title bar (CWindowChrome.cpp:94-109 at c29edd64), as
/// PowerToys Settings, the WinUI Gallery and Files get it. Issun's windows
/// keep Windows' title bar, so they opened with no control focused. Page Down
/// did nothing in the main window until Tab was pressed, and a screen reader
/// started on a pane without a name. When the person came back from another
/// window, WinUI focused the page's first control, which in setup can be Turn
/// on Funnel, and Enter then pressed it in place of Next (the guidelines
/// check of Dec 27, 2026).
///
/// Code sets the focus, so WinUI draws its outline only when the keyboard was
/// used last, which it asks Windows as the window opens
/// (XamlIslandRoot.cpp:1201-1215, CoerceFocusState in focusmgr.cpp), and the
/// page doesn't scroll to it (focusmgr.cpp:2010-2014).
///
/// Each window asks its view for it as the view loads, and the focus is still
/// there when Windows activates the window later. The views don't do it by
/// themselves, because --screenshot shows them in a window of its own, and
/// nothing has the focus in a picture.
///
/// Don't wait for the window with an InputActivationListener. A window that has
/// had one can end Issun after it closes, inside Microsoft.UI.Input.dll
/// (Windows App SDK 2.6.5, HISTORY.md, Dec 30, 2026).
/// </summary>
internal static class FirstFocus
{
    /// <summary>Focuses <paramref name="control"/> and logs which one it is.</summary>
    /// <param name="tag">The log line's tag: "setup" or "ui", the window it's in.</param>
    public static void Give(Control? control, string tag)
    {
        var took = control?.Focus(FocusState.Programmatic) ?? false;
        var name = control is null ? "nothing"
            : AutomationProperties.GetName(control) is { Length: > 0 } said ? said
            : AutomationProperties.GetAutomationId(control) is { Length: > 0 } id ? id
            : control.GetType().Name;
        Log.Write($"[{tag:public}] the window's first focus: {name}{(took ? "" : ", which didn't take it"):public}");
    }
}
