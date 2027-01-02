// The card that connects a relay: the status, the QR code, the endpoint, the key, a
// new key and the port, with the owner's words from the Windows app. The main page
// and setup's second step each have one, as Windows' setup and main window share one
// control, which the owner asked for on Nov 12, 2026.
import QtQuick
import QtQuick.Layouts
import QtQuick.Controls as QQC2
import org.kde.kirigami as Kirigami
import org.kde.kirigamiaddons.formcard as FormCard
import io.github.kaydenpmd.issun

FormCard.FormCard {
    id: card

    // The endpoint the code and the copy button hold, and the code's text.
    readonly property string codeEndpoint: issun.codeEndpoint(endpointField.text, issun.ownEndpoint)
    readonly property string codePayload: issun.payload(card.codeEndpoint, issun.key)

    FormCard.FormTextDelegate {
        id: statusRow

        visible: issun.sources.length === 0
        text: "Status"
        description: issun.sourceStatus
        trailing: QQC2.BusyIndicator {
            visible: running
            running: !issun.sourceConnected
            implicitWidth: Kirigami.Units.iconSizes.smallMedium
            implicitHeight: Kirigami.Units.iconSizes.smallMedium
        }
    }

    // The same row once Issun knows what is connected. It opens into a list of that, as
    // the row in Ammy does (the owner, Jan 1, 2027: "same approach in issun since i'll
    // want to connect that to multiple").
    FormCard.FormDelegateCollapsible {
        id: sourceList

        visible: issun.sources.length > 0
        text: "Status"
        description: issun.sourceStatus
        expanded: issun.sourcesExpanded
        onExpandedChanged: issun.keepSourcesExpanded(expanded)

        Repeater {
            model: issun.sources

            ColumnLayout {
                id: source

                required property int index
                required property string modelData

                spacing: 0

                FormCard.FormDelegateSeparator {
                    visible: source.index > 0
                }

                FormCard.FormTextDelegate {
                    text: source.modelData
                }
            }
        }
    }

    FormCard.FormDelegateSeparator {
        above: issun.sources.length > 0 ? sourceList.itemAboveNext : statusRow
        below: collapsible.itemBelowPrev
    }

    FormCard.FormDelegateCollapsible {
        id: collapsible

        text: "QR Code"
        expanded: issun.showQrCode
        onExpandedChanged: issun.log(`[ui] QR code ${expanded ? "shown" : "hidden"}`)

        FormCard.AbstractFormDelegate {
            background: null
            focusPolicy: Qt.NoFocus
            contentItem: Item {
                implicitHeight: code.height
                QrCode {
                    id: code

                    anchors.horizontalCenter: parent.horizontalCenter
                    // The size the GNOME window draws its code at.
                    width: 200
                    height: 200
                    text: card.codePayload
                    dark: Kirigami.ColorUtils.brightnessForColor(Kirigami.Theme.backgroundColor) === Kirigami.ColorUtils.Dark
                    Accessible.role: Accessible.Graphic
                    Accessible.name: "QR code with the endpoint and key"
                }
            }
        }
    }

    FormCard.FormDelegateSeparator {
        above: collapsible.itemAboveNext
        below: endpointField
    }

    FormCard.FormTextFieldDelegate {
        id: endpointField

        // Whether the field differs from Issun's own endpoint, which it follows
        // until then.
        property bool edited: false

        label: "Endpoint"
        status: Kirigami.MessageType.Error
        // The Windows app's words for the same mistake.
        statusMessage: issun.isAddress(text) ? "" : "Enter a valid endpoint, like https://example.com/now-playing."
        onTextEdited: {
            const now = text !== issun.ownEndpoint;
            if (now !== edited)
                issun.log(now ? "[ui] endpoint edited" : "[ui] endpoint edit undone");
            edited = now;
        }

        // Not a binding: Kirigami Addons keeps the caller's binding while the field
        // is typed in, so every snapshot would put Issun's endpoint back.
        Component.onCompleted: text = issun.ownEndpoint
        Connections {
            target: issun
            function onChanged() {
                if (!endpointField.edited && endpointField.text !== issun.ownEndpoint)
                    endpointField.text = issun.ownEndpoint;
            }
        }

        trailing: CopyButton {
            text: "Copy Endpoint to Clipboard"
            enabled: card.codeEndpoint !== ""
            onClicked: issun.copyToClipboard(card.codeEndpoint, "endpoint", "Endpoint copied to clipboard")
        }
    }

    FormCard.FormDelegateSeparator {}

    // The key as Kirigami's password field shows one, with its own Show Password
    // button, read-only because only New Key changes it.
    FormCard.AbstractFormDelegate {
        background: null
        focusPolicy: Qt.NoFocus
        contentItem: ColumnLayout {
            spacing: Kirigami.Units.smallSpacing

            QQC2.Label {
                Layout.fillWidth: true
                text: "Key"
                Accessible.ignored: true
            }

            RowLayout {
                spacing: Kirigami.Units.smallSpacing

                Kirigami.PasswordField {
                    Layout.fillWidth: true
                    text: issun.key
                    readOnly: true
                    placeholderText: ""
                    Accessible.name: "Key"
                }

                CopyButton {
                    text: "Copy Key to Clipboard"
                    enabled: issun.key !== ""
                    onClicked: issun.copyToClipboard(issun.key, "key", "Key copied to clipboard")
                }
            }
        }
    }

    FormCard.FormDelegateSeparator {}

    FormCard.FormButtonDelegate {
        text: "New Key"
        onClicked: issun.newKey()
    }

    FormCard.FormDelegateSeparator {}

    FormCard.FormTextDelegate {
        text: "Port"
        description: issun.port > 0 ? String(issun.port) : ""
    }
}
