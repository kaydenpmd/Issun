// One step of setup, on the first run and from Set Up Again…: Tailscale, connecting
// the relay, then starting at login, as the Windows app's setup and the GNOME
// window's have them. The headings and descriptions are the owner's words from
// Windows' setup, in KDE's capitals, with "computer" for "PC". Each step is a layer
// over the main page, with Next or Finish at its foot, the words KDE's assistant
// dialogs use.
import QtQuick
import QtQuick.Layouts
import QtQuick.Controls as QQC2
import org.kde.kirigami as Kirigami
import org.kde.kirigamiaddons.formcard as FormCard

FormCard.FormCardPage {
    id: page

    property int step: 0
    // The first run's choice to start at login is on, and later ones are as they were.
    property bool startAtLogin: true

    readonly property var steps: [
        {
            heading: "Make This Computer Reachable With a Tailscale Funnel",
            description: "This step will give your computer a persistent address to connect to. Without one, you’ll be stuck with a rotating IP address. Tailscale is a free service."
        },
        {
            heading: "Connect Your Relay",
            description: "Complete these fields in the service that you’re connecting to Issun."
        },
        {
            heading: "Start at Login",
            description: "Issun keeps showing what’s playing on Discord while its window is closed. To quit Issun, choose Quit in the main menu."
        }
    ]
    readonly property bool last: step === steps.length - 1

    title: "Set Up Issun"

    Component.onCompleted: startAtLogin = issun.firstRun || issun.startAtLogin

    function next() {
        const window = page.QQC2.ApplicationWindow.window;
        if (!last) {
            issun.log(`[setup] Next, on step ${step + 1}`);
            window.pageStack.layers.push(Qt.resolvedUrl("SetupPage.qml"), { step: step + 1 });
            return;
        }
        issun.finishSetup(page.startAtLogin);
        window.pageStack.layers.clear();
    }

    // Turning Funnel on can fail here, over the main page's messages, so its
    // message shows on this step too.
    header: ProblemMessages {
        names: ["funnel"]
    }

    ColumnLayout {
        Layout.fillWidth: true
        Layout.maximumWidth: Kirigami.Units.gridUnit * 30
        Layout.alignment: Qt.AlignHCenter
        Layout.topMargin: Kirigami.Units.gridUnit
        Layout.bottomMargin: Kirigami.Units.largeSpacing
        Layout.leftMargin: Kirigami.Units.largeSpacing
        Layout.rightMargin: Kirigami.Units.largeSpacing
        spacing: Kirigami.Units.largeSpacing

        Kirigami.Heading {
            Layout.fillWidth: true
            level: 1
            text: page.steps[page.step].heading
            wrapMode: Text.Wrap
            horizontalAlignment: Text.AlignHCenter
        }

        QQC2.Label {
            Layout.fillWidth: true
            text: page.steps[page.step].description
            wrapMode: Text.Wrap
            horizontalAlignment: Text.AlignHCenter
        }
    }

    // 1. Tailscale.
    FormCard.FormCard {
        visible: page.step === 0

        FormCard.FormTextDelegate {
            text: "Tailscale"
            description: issun.tailscaleSentence
        }

        FormCard.FormDelegateSeparator {
            visible: issun.tailscaleMissing
        }

        FormCard.FormLinkDelegate {
            text: "Download Tailscale"
            url: issun.tailscaleMissing ? "https://tailscale.com/download/linux" : ""
            onClicked: issun.log(`[setup] Download Tailscale: ${url}`)
        }

        FormCard.FormDelegateSeparator {
            visible: issun.offerFunnel
        }

        FormCard.FormButtonDelegate {
            visible: issun.offerFunnel
            enabled: !issun.funnelBusy
            text: "Turn On Funnel"
            onClicked: issun.turnOnFunnel()
        }

        FormCard.FormDelegateSeparator {}

        FormCard.FormButtonDelegate {
            text: "Check Again"
            onClicked: issun.checkTailscale()
        }
    }

    // 2. The relay.
    SourceCard {
        visible: page.step === 1
        withPort: false
    }

    // 3. Starting at login.
    FormCard.FormCard {
        visible: page.step === 2

        FormCard.FormSwitchDelegate {
            text: "Start at login"
            checked: page.startAtLogin
            // A screen reader's Toggle sets checked without toggled, as on the main page.
            onCheckedChanged: page.startAtLogin = checked
        }
    }

    footer: QQC2.DialogButtonBox {
        QQC2.Button {
            text: page.last ? "Finish" : "Next"
            icon.name: page.last ? "dialog-ok-apply" : "go-next"
            QQC2.DialogButtonBox.buttonRole: QQC2.DialogButtonBox.AcceptRole
            onClicked: page.next()
        }
    }
}
