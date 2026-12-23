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

    title: "Issun"

    header: ProblemMessages {}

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

    FormCard.FormCard {
        FormCard.FormSwitchDelegate {
            text: "Start at login"
            checked: issun.startAtLogin
            onToggled: issun.setStartAtLogin(checked)
        }

        FormCard.FormDelegateSeparator {}

        FormCard.FormSwitchDelegate {
            text: "Public now playing"
            description: "Lets a web page read what’s playing from this computer’s address without the key."
            checked: issun.publicRead
            onToggled: issun.setPublicRead(checked)
        }

        FormCard.FormDelegateSeparator {}

        // Kasts' own words for its tray icon. KDE's guidelines make a tray icon
        // opt-in, and shown only while something's wrong and the window is closed.
        FormCard.FormSwitchDelegate {
            text: "Show icon in system tray"
            description: "The icon appears only while something needs attention and the window is closed."
            checked: issun.trayIcon
            onToggled: issun.setTrayIcon(checked)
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
