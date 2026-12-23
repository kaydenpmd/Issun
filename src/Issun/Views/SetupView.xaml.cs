using System.ComponentModel;
using Issun.Core;
using Issun.ViewModels;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Animation;

namespace Issun.Views;

public sealed partial class SetupView : UserControl
{
    private SetupPage _shown;

    public SetupView(SetupViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
        PairingHost.Content = new PairingCards(viewModel.Pairing);
        // The pages are written in StepStore for x:Bind's sake; the Frame's
        // pages hold them from here on.
        StepStore.Children.Clear();

        // The window opens on its page at once, as windows do; only moving
        // between pages animates.
        _shown = viewModel.Page;
        Pages.Navigate(typeof(SetupStep), StepFor(_shown), new SuppressNavigationTransitionInfo());
        viewModel.PropertyChanged += OnViewModelChanged;
        Announce.WhenStarted(viewModel.GetTailscaleCommand, InstallingText);
    }

    public SetupViewModel ViewModel { get; }

    /// <summary>
    /// Next only checks and moves on, so it's where the keyboard starts. A
    /// screen reader is told the first page's main instruction as it is told
    /// the later ones.
    /// </summary>
    internal void TakeFocus()
    {
        FirstFocus.Give(NextButton, "setup");
        Announce.Line(StepFor(_shown).Title);
    }

    private readonly Dictionary<SetupPage, StepSlot> _slots = new();

    private StepSlot StepFor(SetupPage page)
    {
        if (!_slots.TryGetValue(page, out var slot))
        {
            slot = page switch
            {
                SetupPage.Tailscale => new StepSlot(TailscaleStep, TailscaleTitle),
                SetupPage.Source => new StepSlot(SourceStep, SourceTitle),
                SetupPage.StartWithWindows => new StepSlot(StartStep, StartTitle),
                _ => new StepSlot(ShareStep, ShareTitle),
            };
            _slots[page] = slot;
        }
        return slot;
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SetupViewModel.TailscaleError) && !string.IsNullOrEmpty(ViewModel.TailscaleError))
            ShowReason(TailscaleReason);
        if (e.PropertyName == nameof(SetupViewModel.ShareLogError) && ViewModel.ShareLogError is not null)
            ShowReason(ShareReason);
        if (e.PropertyName != nameof(SetupViewModel.Page) || ViewModel.Page == _shown)
            return;
        // Microsoft's horizontal slide, "to show that sibling pages appear next
        // to each other" (Page transitions, learn.microsoft.com, updated
        // 2026-03-26; the design library's microsoft/windows-page-transitions):
        // a later page comes in from the right, an earlier one from the left.
        // WinUI's own transition, so its timing and curve are Windows', and it
        // stays still when Windows' animation effects are off.
        var forward = ViewModel.Page > _shown;
        var effect = forward ? SlideNavigationTransitionEffect.FromRight : SlideNavigationTransitionEffect.FromLeft;
        Log.Write($"[setup] slide {(forward ? "from the right" : "from the left"):public} to the {SetupViewModel.Describe(ViewModel.Page):public} page");
        _shown = ViewModel.Page;
        var slot = StepFor(_shown);
        Pages.Navigate(typeof(SetupStep), slot, new SlideNavigationTransitionInfo { Effect = effect });
        // Focus stays on Back, Skip or Next, below the page, so a screen
        // reader is told the new page's main instruction.
        Announce.Line(slot.Title);
    }

    /// <summary>
    /// The reason why Next or a button on the Tailscale page didn't go through
    /// is the page's last line, and so is Finish's on the last page. Where the page scrolls, which it does at a
    /// large text size or in a short window, the line was behind the row of
    /// buttons, so Next seemed to do nothing (text size 225%, the guidelines
    /// check of Dec 27, 2026). Microsoft's guide for error messages asks an
    /// app to scroll the mistake into view. Only setup does this, so the main
    /// window's page never moves by itself. Queued, so the bindings that show
    /// the line have run.
    /// </summary>
    private void ShowReason(ErrorLine reason) =>
        DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            Scroller.UpdateLayout();
            if (Scroller.ScrollableHeight <= 0)
                return;
            Log.Write($"[setup] the page scrolls ({Scroller.ScrollableHeight:0} epx), so the reason on the {SetupViewModel.Describe(ViewModel.Page):public} page is brought into view");
            reason.StartBringIntoView();
        });
}
