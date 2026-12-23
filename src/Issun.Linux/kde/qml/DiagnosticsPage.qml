// The Diagnostics page: the source's last report, the check-in history and the log,
// as the GNOME window's and the Windows app's Diagnostics have them.
import QtQuick
import QtQuick.Layouts
import org.kde.kirigami as Kirigami
import org.kde.kirigamiaddons.formcard as FormCard

FormCard.FormCardPage {
    id: page

    property string history: "Loading…"

    title: "Diagnostics"

    function refresh(asked) {
        if (asked)
            issun.log("[ui] Refresh, on the check-in history");
        page.history = "Loading…";
        issun.refreshHistory();
    }

    Component.onCompleted: refresh(false)

    Connections {
        target: issun
        function onHistoryReady(text) {
            page.history = text;
        }
    }

    FormCard.FormHeader {
        title: "The Source’s Last Report"
    }

    FormCard.FormCard {
        TextBlock {
            text: issun.diagSummary || "The source hasn’t sent a report yet."
        }
    }

    FormCard.FormHeader {
        title: "Check-In History"
        // KDE's standard Refresh: its text, icon and shortcut.
        actions: [
            Kirigami.Action {
                text: "Refresh"
                icon.name: "view-refresh"
                shortcut: StandardKey.Refresh
                onTriggered: page.refresh(true)
            }
        ]
    }

    FormCard.FormCard {
        TextBlock {
            text: page.history
        }
    }

    FormCard.FormHeader {
        title: "Log"
    }

    FormCard.FormCard {
        FormCard.FormButtonDelegate {
            text: "Open Log"
            onClicked: issun.openLog(false)
        }

        FormCard.FormDelegateSeparator {}

        // KDE's own words for showing a file in its folder.
        FormCard.FormButtonDelegate {
            text: "Open Containing Folder"
            onClicked: issun.openLog(true)
        }
    }

    // A block of text in a card, in the fixed-width font, which can be selected and
    // copied.
    component TextBlock: FormCard.AbstractFormDelegate {
        id: block

        background: null
        focusPolicy: Qt.NoFocus
        contentItem: Kirigami.SelectableLabel {
            text: block.text
            font: Kirigami.Theme.fixedWidthFont
            wrapMode: TextEdit.Wrap
            textFormat: TextEdit.PlainText
        }
    }
}
