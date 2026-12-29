using Issun.Core;
using Issun.ViewModels;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Issun.Views;

/// <summary>
/// <c>v:Announce.Changes="Polite"</c>, or <c>"Assertive"</c> for an error, on a
/// TextBlock: a screen reader reads the line out when its words appear or
/// change, wherever focus is. Narrator said nothing when Apply showed Saved
/// or an error appeared (code review, Nov 27, 2026). The words read are the
/// line's own, sent as the UI Automation notification WinUI's InfoBar raises
/// when it opens, with InfoBar's choices: a status waits its turn, and an
/// error interrupts. ErrorLine sets Assertive, so every error line is read
/// out.
/// </summary>
public static class Announce
{
    public static readonly DependencyProperty ChangesProperty = DependencyProperty.RegisterAttached(
        "Changes", typeof(AutomationLiveSetting), typeof(Announce), new PropertyMetadata(AutomationLiveSetting.Off, OnChangesSet));

    public static AutomationLiveSetting GetChanges(DependencyObject d) => (AutomationLiveSetting)d.GetValue(ChangesProperty);

    public static void SetChanges(DependencyObject d, AutomationLiveSetting value) => d.SetValue(ChangesProperty, value);

    // Set once, in XAML, so each line's callbacks are registered once.
    private static void OnChangesSet(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not TextBlock line)
            return;
        var error = e.NewValue is AutomationLiveSetting.Assertive;
        line.RegisterPropertyChangedCallback(TextBlock.TextProperty, (_, _) => Line(line, error));
        line.RegisterPropertyChangedCallback(LinkTextBlock.TextProperty, (_, _) => Line(line, error));
    }

    /// <summary>
    /// Reads the line out once the bindings behind the change have all run,
    /// so an error is read after it's shown, and only if it can be seen then.
    /// The views call this themselves for a line that takes another's place
    /// without changing its words (Connected for Waiting...), and for a setup
    /// page's main instruction when the page changes. ProblemInfoBar calls it
    /// for a message that changes while it's open.
    /// </summary>
    public static void Line(TextBlock line, bool error = false) =>
        line.DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            try
            {
                if (!Seen(line))
                    return;
                var peer = FrameworkElementAutomationPeer.CreatePeerForElement(line);
                var words = peer.GetName();
                if (string.IsNullOrEmpty(words))
                    return;
                peer.RaiseNotificationEvent(AutomationNotificationKind.Other,
                    error ? AutomationNotificationProcessing.ImportantAll : AutomationNotificationProcessing.CurrentThenMostRecent,
                    words, error ? "IssunError" : "IssunStatus");
            }
            catch (Exception ex)
            {
                Log.Write($"[ui] couldn't tell screen readers about a change: {ex.GetType().Name}: {ex.Message}");
            }
        });

    /// <summary>
    /// Tells screen readers a few words that the screen shows without words,
    /// such as "Copied" for a Copy button's check mark. WinUI Gallery's and
    /// PowerToys' CopyButton announce theirs the same way, as an action that
    /// completed, of which only the most recent is read.
    /// </summary>
    public static void Say(UIElement from, string words)
    {
        try
        {
            if (Seen(from))
                FrameworkElementAutomationPeer.CreatePeerForElement(from).RaiseNotificationEvent(
                    AutomationNotificationKind.ActionCompleted, AutomationNotificationProcessing.ImportantMostRecent, words, "IssunAction");
        }
        catch (Exception ex)
        {
            Log.Write($"[ui] couldn't tell screen readers about a change: {ex.GetType().Name}: {ex.Message}");
        }
    }

    /// <summary>
    /// Reads a progress line out each time its command starts. For a line that
    /// shows only while the command runs and never changes its words, such as
    /// "Working…" and "Installing Tailscale…".
    /// </summary>
    public static void WhenStarted(AsyncCommand command, TextBlock line) =>
        command.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(AsyncCommand.IsRunning) && command.IsRunning)
                Line(line);
        };

    /// <summary>In a window that's showing, with nothing over it collapsed.</summary>
    private static bool Seen(UIElement line)
    {
        if (line.XamlRoot is not { IsHostVisible: true })
            return false;
        for (DependencyObject? e = line; e is not null; e = VisualTreeHelper.GetParent(e))
        {
            if (e is UIElement { Visibility: Visibility.Collapsed })
                return false;
        }
        return true;
    }
}
