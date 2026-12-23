// An inline message at the top of the page for each thing that's wrong, only while
// it's wrong, with the buttons that fix it, as System Settings' Remote Desktop page
// shows its warnings (design library, linux/kde-settings-remote-desktop/). Each
// holds whole sentences, as Windows' InfoBars do.
import QtQuick
import QtQuick.Layouts
import org.kde.kirigami as Kirigami

ColumnLayout {
    id: messages

    // Only these problems, by name, or all of them when it's empty.
    property var names: []

    spacing: 0

    Repeater {
        model: messages.names.length > 0 ? issun.problems.filter(problem => messages.names.includes(problem.name)) : issun.problems

        delegate: Kirigami.InlineMessage {
            id: message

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

            actions: [
                Kirigami.Action {
                    text: "Turn On Funnel"
                    visible: message.modelData.actions.indexOf("funnel") >= 0
                    enabled: !issun.funnelBusy
                    onTriggered: issun.turnOnFunnel()
                },
                Kirigami.Action {
                    text: "Check Again"
                    visible: message.modelData.actions.indexOf("check") >= 0
                    onTriggered: issun.checkTailscale()
                }
            ]
        }
    }
}
