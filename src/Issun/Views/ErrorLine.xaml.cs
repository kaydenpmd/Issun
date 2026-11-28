using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Issun.Views;

/// <summary>
/// An error line with InfoBar's error icon: <c>&lt;v:ErrorLine Text="{x:Bind ViewModel.KeyProblem}" /&gt;</c>.
/// It shows only while the text has words, so it needs no Visibility binding.
/// </summary>
public sealed partial class ErrorLine : UserControl
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text), typeof(string), typeof(ErrorLine), new PropertyMetadata(null, OnTextChanged));

    public ErrorLine()
    {
        InitializeComponent();
    }

    public string? Text
    {
        get => (string?)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    private static void OnTextChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var line = (ErrorLine)d;
        var text = e.NewValue as string;
        line.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
        line.Words.Text = text ?? "";
    }
}
