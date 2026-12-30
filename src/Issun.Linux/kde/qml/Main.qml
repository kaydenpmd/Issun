// Issun's KDE window, built as KDE's own apps build theirs (design library,
// linux/kde-settings-remote-desktop/, linux/kde-connect/ and linux/kde-kasts/): one
// page of Kirigami Addons' cards under headings, an inline message at the top for
// each thing that's wrong while it's wrong, and the main menu in the toolbar.
// Diagnostics, setup and About Issun are pages of their own.
//
// Words follow the interface-text rulebook's KDE section: title case for headings,
// buttons and menu items, sentence case for switches, descriptions and messages,
// curly apostrophes. The owner's words from the Windows app keep their words in
// KDE's capitals. Issun names Discord, never the app that sends it songs.
import QtQuick
import QtQuick.Controls as QQC2
import org.kde.kirigami as Kirigami
import org.kde.kirigamiaddons.formcard as FormCard

Kirigami.ApplicationWindow {
    id: root

    title: "Issun"
    // Wide enough for Kirigami Addons' cards at their widest, 30 grid units, with
    // the page's margins, and as tall as KDE Connect's window, 720 px at Plasma's
    // default 18 px grid unit (design library, linux/kde-connect/).
    width: Kirigami.Units.gridUnit * 36
    height: Kirigami.Units.gridUnit * 40
    minimumWidth: Kirigami.Units.gridUnit * 22
    minimumHeight: Kirigami.Units.gridUnit * 20
    // Shown by the controller, so --background starts with no window.
    visible: false

    function showWindow() {
        root.visible = true;
        root.raise();
        root.requestActivate();
    }

    // What setup's switch says. Each step is a new page whenever it opens, so the
    // window keeps it, and going back a step and on again leaves it as it was.
    QtObject {
        id: setupChoices

        property bool startAtLogin
    }

    // Setup's steps are layers over the main page, one a step, so the toolbar's
    // back button goes to the step before and leaves setup from the first. The last
    // step's switch starts on in the setup that opens by itself, and as the person
    // left it in one they open.
    function openSetup(step, startAtLogin) {
        setupChoices.startAtLogin = startAtLogin;
        // What an earlier setup said about a Funnel it couldn't turn on may be over.
        issun.dismissProblem("funnel");
        root.pageStack.layers.clear();
        for (let i = 0; i <= step; ++i)
            root.pageStack.layers.push(Qt.resolvedUrl("SetupPage.qml"), { step: i, choices: setupChoices }, i < step ? QQC2.StackView.Immediate : QQC2.StackView.PushTransition);
        issun.log(`[setup] opened on step ${step + 1}, with Start at login ${startAtLogin ? "on" : "off"}`);
    }

    globalDrawer: Kirigami.GlobalDrawer {
        isMenu: true
        actions: [
            Kirigami.Action {
                text: "Set Up Again…"
                onTriggered: {
                    issun.log("[ui] main menu: Set Up Again…");
                    root.openSetup(0, issun.startAtLogin);
                }
            },
            Kirigami.Action {
                text: "About Issun"
                icon.name: "io.github.kaydenpmd.Issun"
                onTriggered: {
                    issun.log("[ui] main menu: About Issun");
                    root.pageStack.layers.push(aboutPage);
                }
            },
            Kirigami.Action {
                separator: true
            },
            // KDE's standard Quit: its text, icon and shortcut.
            Kirigami.Action {
                text: "Quit"
                icon.name: "application-exit"
                shortcut: StandardKey.Quit
                onTriggered: issun.quit("the main menu")
            }
        ]
    }

    pageStack.initialPage: MainPage {}

    Component {
        id: aboutPage
        FormCard.AboutPage {}
    }

    Connections {
        target: issun
        function onShowRequested() {
            root.showWindow();
        }
        function onSetupRequested(page) {
            root.openSetup(page, true);
        }
        function onPassiveMessage(text) {
            root.showPassiveNotification(text);
        }
    }

    Connections {
        target: root.pageStack.layers
        function onDepthChanged() {
            const page = root.pageStack.layers.currentItem;
            issun.log(`[ui] page: ${page && page.title ? page.title : "Issun"}`);
        }
    }

    Connections {
        target: root.pageStack
        function onCurrentItemChanged() {
            const page = root.pageStack.currentItem;
            if (page)
                issun.log(`[ui] page: ${page.title || "Issun"}`);
        }
    }
}
