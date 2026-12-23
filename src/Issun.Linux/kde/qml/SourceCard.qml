// The card that connects a relay: the status, the QR code, the endpoint, the key, a
// new key and the port, with the owner's words from the Windows app. The main page
// and setup's second step each have one.
import QtQuick
import QtQuick.Layouts
import QtQuick.Controls as QQC2
import org.kde.kirigami as Kirigami
import org.kde.kirigamiaddons.formcard as FormCard
import io.github.kaydenpmd.issun

FormCard.FormCard {
    id: card

    property bool withStatus: true
    property bool withPort: true

    // The endpoint the code and the copy button hold. The dependencies are named,
    // because QML can't see what the controller reads.
    readonly property string codeEndpoint: {
        issun.ownEndpoint;
        return issun.codeEndpoint(endpointField.text);
    }
    readonly property string codePayload: {
        issun.key;
        issun.ownEndpoint;
        return issun.codePayload(endpointField.text);
    }

    FormCard.FormTextDelegate {
        visible: card.withStatus
        text: "Status"
        description: issun.sourceConnected ? "Connected" : "Waiting…"
        trailing: QQC2.BusyIndicator {
            visible: running
            running: !issun.sourceConnected
            implicitWidth: Kirigami.Units.iconSizes.smallMedium
            implicitHeight: Kirigami.Units.iconSizes.smallMedium
        }
    }

    FormCard.FormDelegateSeparator {
        visible: card.withStatus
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
        text: issun.ownEndpoint
        status: Kirigami.MessageType.Error
        // The Windows app's words for the same mistake.
        statusMessage: issun.isAddress(text) ? "" : "Enter an endpoint that starts with https://."
        onTextEdited: {
            const now = text !== issun.ownEndpoint;
            if (now !== edited)
                issun.log(now ? "[ui] endpoint edited" : "[ui] endpoint edit undone");
            edited = now;
        }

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
            onClicked: issun.copyToClipboard(card.codeEndpoint, "endpoint")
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
                    onClicked: issun.copyToClipboard(issun.key, "key")
                }
            }
        }
    }

    FormCard.FormDelegateSeparator {}

    FormCard.FormButtonDelegate {
        text: "New Key"
        onClicked: issun.newKey()
    }

    FormCard.FormDelegateSeparator {
        visible: card.withPort
    }

    FormCard.FormTextDelegate {
        visible: card.withPort
        text: "Port"
        description: issun.port > 0 ? String(issun.port) : ""
    }
}
