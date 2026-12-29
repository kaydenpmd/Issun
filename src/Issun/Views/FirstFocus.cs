using Issun.Core;
using Microsoft.UI.Input;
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
/// page doesn't scroll to it (focusmgr.cpp:2010-2014). Only an active window
/// gets it, as in WinUI's own code, so --screenshot's window, which is never
/// activated, takes no focus.
/// </summary>
internal static class FirstFocus
{
    /// <summary>
    /// Focuses the control that <paramref name="pick"/> returns, once: when
    /// the view has loaded if its window is active by then, and else when the
    /// window is first activated.
    /// </summary>
    /// <param name="tag">The log lines' tag: "setup" or "ui", the window it's in.</param>
    public static void Give(FrameworkElement view, string tag, Func<Control?> pick, Action? then = null)
    {
        view.Loaded += OnLoaded;

        void OnLoaded(object sender, RoutedEventArgs e)
        {
            view.Loaded -= OnLoaded;
            try
            {
                var listener = InputActivationListener.GetForWindowId(view.XamlRoot.ContentIslandEnvironment.AppWindowId);
                if (listener.State == InputActivationState.Activated)
                {
                    Focus();
                    return;
                }
                Log.Write($"[{tag}] the window isn't active as it loads, so its first focus waits until it is");
                listener.InputActivationChanged += OnActivated;

                void OnActivated(InputActivationListener source, InputActivationListenerActivationChangedEventArgs args)
                {
                    if (listener.State != InputActivationState.Activated)
                        return;
                    listener.InputActivationChanged -= OnActivated;
                    Focus();
                }
            }
            catch (Exception ex)
            {
                Log.Write($"[{tag}] couldn't give the window its first focus: {ex.GetType().Name}: {ex.Message}");
            }
        }

        void Focus()
        {
            var control = pick();
            var took = control?.Focus(FocusState.Programmatic) ?? false;
            var name = control is null ? "nothing"
                : AutomationProperties.GetName(control) is { Length: > 0 } said ? said
                : AutomationProperties.GetAutomationId(control) is { Length: > 0 } id ? id
                : control.GetType().Name;
            Log.Write($"[{tag}] the window's first focus: {name}{(took ? "" : ", which didn't take it")}");
            then?.Invoke();
        }
    }
}
