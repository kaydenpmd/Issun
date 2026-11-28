using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Issun.Views;

/// <summary>
/// InfoBar's icon for a severity, beside words that say the same: Connected's
/// mark, an error line's icon, a warning's. <c>&lt;v:SeverityIcon Severity="Error" /&gt;</c>.
/// </summary>
public sealed partial class SeverityIcon : UserControl
{
    private InfoBarSeverity _severity;

    public SeverityIcon()
    {
        InitializeComponent();
    }

    /// <summary>Success, Warning or Error. Informational draws nothing, as nothing here uses it.</summary>
    public InfoBarSeverity Severity
    {
        get => _severity;
        set
        {
            _severity = value;
            SuccessIcon.Visibility = value == InfoBarSeverity.Success ? Visibility.Visible : Visibility.Collapsed;
            WarningIcon.Visibility = value == InfoBarSeverity.Warning ? Visibility.Visible : Visibility.Collapsed;
            ErrorIcon.Visibility = value == InfoBarSeverity.Error ? Visibility.Visible : Visibility.Collapsed;
        }
    }
}
