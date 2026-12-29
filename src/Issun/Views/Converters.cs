using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Issun.Views;

/// <summary>
/// Functions for x:Bind, in place of the WPF build's value converters:
/// <c>Visibility="{x:Bind v:Bind.Present(ViewModel.FunnelOutput), FallbackValue=Collapsed}"</c>.
/// x:Bind calls them again whenever the property they're given changes, except
/// when it changes to null. The generated code then skips the function and
/// keeps its last result. So every <see cref="Present"/> binding
/// has FallbackValue=Collapsed, which the generated code applies on null
/// instead. Without it a message that was shown and then cleared stayed on
/// screen empty: setup's gray Funnel box after a failed, then successful, Turn
/// on Funnel (Nov 16, 2026). Visible, Hidden and Not take bools, never null.
/// </summary>
public static class Bind
{
    /// <summary>Visible when true.</summary>
    public static Visibility Visible(bool value) => value ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>Collapsed when true: the inverse of <see cref="Visible"/>.</summary>
    public static Visibility Hidden(bool value) => value ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>The Opacity that hides an element and keeps its place in the layout, where <see cref="Hidden"/> gives the place up.</summary>
    public static double Transparent(bool value) => value ? 0 : 1;

    public static bool Not(bool value) => !value;

    /// <summary>Visible when the value is a non-empty string or any other non-null object.</summary>
    public static Visibility Present(object? value) =>
        value is null || value is string { Length: 0 } ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>An InfoBar's warning when true, and its error otherwise.</summary>
    public static InfoBarSeverity Severity(bool warning) => warning ? InfoBarSeverity.Warning : InfoBarSeverity.Error;
}
