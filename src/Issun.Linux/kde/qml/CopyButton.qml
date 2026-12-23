// An icon-only copy button, as System Settings' Remote Desktop page has beside its
// address, with its text as the tooltip in title case (design library,
// linux/kde-settings-remote-desktop/). After a copy, the controller shows a passive
// notification, as KDE's own apps do (Controller::copyToClipboard).
import QtQuick
import QtQuick.Controls as QQC2
import org.kde.kirigami as Kirigami

QQC2.ToolButton {
    icon.name: "edit-copy-symbolic"
    display: QQC2.AbstractButton.IconOnly
    QQC2.ToolTip.text: text
    QQC2.ToolTip.visible: hovered
    QQC2.ToolTip.delay: Kirigami.Units.toolTipDelay
}
