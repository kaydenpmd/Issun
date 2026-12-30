// The main page: what's playing, the relay's connection, the settings and a way to
// the diagnostics, each a card under a heading, as KDE Connect's window and Kasts'
// settings have them.
import QtQuick
import QtQuick.Layouts
import QtQuick.Controls as QQC2
import org.kde.kirigami as Kirigami
import org.kde.kirigamiaddons.formcard as FormCard

FormCard.FormCardPage {
    id: page

    // No title, so Issun's name shows once, in the title bar, as the owner had it on
    // Windows' main window on Dec 12, 2026. None of the KDE apps in the design
    // library, linux/gnome-and-kde/, titles a page with the app's name. The page still
    // has a name for screen readers.
    Accessible.name: "Issun"

    // Nothing about Tailscale, which shows in setup alone since Dec 29, 2026 (the owner:
    // "i don't want issun to depend on tailscale").
    header: ProblemMessages {
        names: ["receiver", "discord"]
    }

    FormCard.FormHeader {
        title: "Now Playing"
    }

    FormCard.FormCard {
        FormCard.FormTextDelegate {
            // The Plasma Media Player widget's own words when nothing plays.
            text: issun.trackTitle || "No media playing"
            description: issun.trackArtist
            descriptionItem.maximumLineCount: 1
            descriptionItem.elide: Text.ElideRight
            leading: Cover {
                source: issun.coverUrl
            }
            leadingPadding: Kirigami.Units.largeSpacing
            Accessible.name: issun.trackTitle ? `Now Playing, ${issun.trackTitle}, ${issun.trackArtist}` : "No media playing"
        }
    }

    FormCard.FormHeader {
        title: "Connect Your Relay"
    }

    SourceCard {}

    FormCard.FormHeader {
        title: "Settings"
    }

    // Each switch's setting follows checked, because a screen reader's default action,
    // Toggle, sets checked and never emits toggled (Qt 6.11's QAccessibleQuickItem::doAction).
    FormCard.FormCard {
        FormCard.FormSwitchDelegate {
            text: "Start at login"
            checked: issun.startAtLogin
            onCheckedChanged: if (checked !== issun.startAtLogin) issun.setStartAtLogin(checked)
        }

        FormCard.FormDelegateSeparator {}

        // Windows' second line shows all the time, with a warning icon while the switch
        // is on. The icon and its color are the ones Kirigami Addons gives a form
        // field's warning (FormInlineMessage.qml at 3adffef).
        FormCard.FormSwitchDelegate {
            text: "Public now playing"
            description: "Lets a web page read what you’re playing from this computer’s address without the key.\nAnyone who has the address can then see what you’re listening to."
            icon.name: issun.publicRead ? "emblem-warning" : ""
            icon.color: Kirigami.Theme.neutralTextColor
            checked: issun.publicRead
            onCheckedChanged: if (checked !== issun.publicRead) issun.setPublicRead(checked)
        }

        FormCard.FormDelegateSeparator {}

        // Kasts' own words for its tray icon. KDE's guidelines make a tray icon
        // opt-in, and shown only while something's wrong and the window is closed.
        FormCard.FormSwitchDelegate {
            text: "Show icon in system tray"
            description: "The icon appears only while something needs attention and the window is closed."
            checked: issun.trayIcon
            onCheckedChanged: if (checked !== issun.trayIcon) issun.setTrayIcon(checked)
        }
    }

    FormCard.FormCard {
        Layout.topMargin: Kirigami.Units.gridUnit

        FormCard.FormButtonDelegate {
            text: "Diagnostics"
            onClicked: page.QQC2.ApplicationWindow.window.pageStack.push(diagnosticsPage)
        }
    }

    Component {
        id: diagnosticsPage
        DiagnosticsPage {}
    }
}
