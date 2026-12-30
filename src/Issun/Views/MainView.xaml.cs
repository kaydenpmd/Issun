using Issun.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace Issun.Views;

/// <summary>
/// The window's content, as a control of its own so --screenshot can lay it
/// out and render it in a window that never reaches the screen.
///
/// Code-behind contains only what bindings can't do: appending to the log box
/// without losing its scroll position.
/// </summary>
public sealed partial class MainView : UserControl
{
    private ScrollViewer? _logScroller;

    public MainView(MainViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
        PairingHost.Content = new PairingCards(viewModel.Pairing);
        viewModel.LogUpdated += OnLogUpdated;
        LogBox.Text = viewModel.LogText;
        LogBox.Loaded += (_, _) =>
        {
            // Opening the section scrolls to the newest line, like a terminal.
            _logScroller = FindScroller(LogBox);
            ScrollLogToEnd();
        };
        Unloaded += (_, _) =>
        {
            viewModel.LogUpdated -= OnLogUpdated;
        };
        // The cover's hairline is one physical pixel at any scale, and follows
        // the window to a screen with another scale.
        Loaded += (_, _) =>
        {
            if (XamlRoot is null)
                return;
            SizeHairline();
            XamlRoot.Changed += (_, _) => SizeHairline();
        };
    }

    /// <summary>The window's first focus is its first control, so that Page Down scrolls from the start.</summary>
    internal void TakeFocus() => FirstFocus.Give(FocusManager.FindFirstFocusableElement(this) as Control, "ui");

    private double _hairlineScale;

    private void SizeHairline()
    {
        var scale = XamlRoot?.RasterizationScale ?? 1;
        if (scale <= 0 || scale == _hairlineScale)
            return;
        _hairlineScale = scale;
        CoverHairline.BorderThickness = new Thickness(1 / scale);
        Core.Log.Write($"[ui] cover hairline: 1 px at scale {scale:0.##} ({1 / scale:0.###} epx)");
        // And the cover itself is decoded to the pixels it's drawn at.
        // (--screenshot sets its own scale after this, on the view model.)
        ViewModel.CoverScale = scale;
    }

    public MainViewModel ViewModel { get; }

    private void OnLogUpdated(string appended, bool reload)
    {
        // Follow new lines only if the person was already at the bottom. If they
        // scrolled up to read something, new lines must not scroll it away.
        var s = _logScroller;
        var atEnd = s is null || s.VerticalOffset + s.ViewportHeight >= s.ExtentHeight - 4;
        var offset = s?.VerticalOffset ?? 0;
        LogBox.Text = reload ? ViewModel.LogText : LogBox.Text + appended;
        if (atEnd)
            ScrollLogToEnd();
        else
            DispatcherQueue.TryEnqueue(() => s?.ChangeView(null, offset, null, disableAnimation: true));
    }

    private void ScrollLogToEnd() =>
        DispatcherQueue.TryEnqueue(() => _logScroller?.ChangeView(null, _logScroller.ScrollableHeight, null, disableAnimation: true));

    private static ScrollViewer? FindScroller(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is ScrollViewer sv)
                return sv;
            if (FindScroller(child) is { } found)
                return found;
        }
        return null;
    }
}
