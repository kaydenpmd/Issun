using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Issun.Views;

/// <summary>
/// A Copy button's word, which gives way to a check mark for about a second
/// after a copy that worked:
/// <c>&lt;v:CopyLabel Text="Copy" Copies="{x:Bind ViewModel.KeyCopied.Copies}" /&gt;</c>
/// as the button's content. It tells a screen reader "Copied" then, from the
/// button. CopyLabel.xaml says where the check mark is from.
/// </summary>
public sealed partial class CopyLabel : UserControl
{
    public static readonly DependencyProperty TextProperty =
        DependencyProperty.Register(nameof(Text), typeof(string), typeof(CopyLabel), new PropertyMetadata(""));

    public static readonly DependencyProperty CopiesProperty =
        DependencyProperty.Register(nameof(Copies), typeof(int), typeof(CopyLabel), new PropertyMetadata(0, OnCopies));

    public CopyLabel() => InitializeComponent();

    /// <summary>The button's word.</summary>
    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    /// <summary>How many copies have worked (Flash.Copies). The check mark plays each time this goes up.</summary>
    public int Copies
    {
        get => (int)GetValue(CopiesProperty);
        set => SetValue(CopiesProperty, value);
    }

    private static void OnCopies(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var label = (CopyLabel)d;
        // A value that a binding sets as the label loads is the count of
        // earlier copies, and not a new copy.
        if (!label.IsLoaded)
            return;
        label.CopiedAnimation.Begin();
        // The button, which is the parent of its content.
        if (label.Parent is UIElement button)
            Announce.Say(button, "Copied");
    }
}
