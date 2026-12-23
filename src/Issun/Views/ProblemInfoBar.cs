using Issun.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Issun.Views;

/// <summary>
/// An InfoBar for something that's wrong, at the top of the main window. It's
/// open while it has a message, and collapsed otherwise, because a closed
/// InfoBar keeps its margin. It can't be closed, because it lasts only as long
/// as its problem (Microsoft Learn, InfoBar, ms.date 2025-02-26: IsClosable
/// for one that has to stay "in view until the status is resolved"). It's an
/// Error unless its Severity is set.
///
/// Its message can be selected and copied, as Issun's error lines can since
/// build 222. InfoBar has no property for that, so this finds the TextBlock
/// named Message in InfoBar's template (WinAppSDK 2.6.5 generic.xaml) when the
/// template is applied, which is when the InfoBar first opens.
///
/// InfoBar tells screen readers its message as it opens and at no other time,
/// so Announce reads out one that changes while it's open. Closing the InfoBar
/// and opening it again, as the same page suggests, takes focus off a button
/// inside it, such as Check again (tried Dec 23, 2026).
/// </summary>
public sealed partial class ProblemInfoBar : InfoBar
{
    private TextBlock? _message;

    public ProblemInfoBar()
    {
        IsClosable = false;
        Severity = InfoBarSeverity.Error;
        Visibility = Visibility.Collapsed;
        RegisterPropertyChangedCallback(MessageProperty, (_, _) => FollowMessage());
    }

    private void FollowMessage()
    {
        if (string.IsNullOrEmpty(Message))
        {
            IsOpen = false;
            Visibility = Visibility.Collapsed;
        }
        else if (IsOpen)
        {
            if (_message is not null)
                Announce.Line(_message, error: true);
        }
        else
        {
            Visibility = Visibility.Visible;
            IsOpen = true;
        }
    }

    protected override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        _message = GetTemplateChild("Message") as TextBlock;
        if (_message is not null)
            _message.IsTextSelectionEnabled = true;
        else
            Log.Write("[ui] an InfoBar's template has no TextBlock named Message, so its message can't be selected and a change to it isn't read out");
    }
}
