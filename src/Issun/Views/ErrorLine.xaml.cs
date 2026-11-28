using Microsoft.UI.Xaml.Controls;

namespace Issun.Views;

/// <summary>
/// An error line with InfoBar's error icon: <c>&lt;v:ErrorLine Text="{x:Bind ViewModel.KeyProblem}" /&gt;</c>.
/// It shows only while the text has words, so it needs no Visibility binding.
/// x:Bind sets <see cref="Text"/> directly, null included.
/// </summary>
public sealed partial class ErrorLine : UserControl
{
    public ErrorLine()
    {
        InitializeComponent();
    }

    public string? Text
    {
        get => Words.Text;
        set
        {
            Visibility = Bind.Present(value);
            Words.Text = value ?? "";
        }
    }
}
