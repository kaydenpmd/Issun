// An inline message at the top of the page for each thing that's wrong, only while
// it's wrong, as System Settings' Remote Desktop page shows its warnings (design
// library, linux/kde-settings-remote-desktop/). Each holds whole sentences, as
// Windows' InfoBars do.
import QtQuick
import QtQuick.Layouts
import org.kde.kirigami as Kirigami

ColumnLayout {
    id: messages

    // The problems this page shows, by name.
    required property var names

    spacing: 0

    Repeater {
        model: issun.problems.filter(problem => messages.names.includes(problem.name))

        delegate: Kirigami.InlineMessage {
            required property var modelData

            Layout.fillWidth: true
            position: Kirigami.InlineMessage.Position.Header
            visible: true
            type: modelData.type === "error" ? Kirigami.MessageType.Error : Kirigami.MessageType.Warning
            text: modelData.text
            showCloseButton: modelData.closable
            onLinkActivated: link => {
                issun.log(`[ui] opened a link in the ${modelData.name} message: ${link}`);
                Qt.openUrlExternally(link);
            }
            // The close button hides the message, and the controller forgets it. A
            // page or a window that hides hides the column too, which isn't a close.
            onVisibleChanged: {
                if (!visible && parent && parent.visible)
                    issun.dismissProblem(modelData.name);
            }
        }
    }
}
