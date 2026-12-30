// What's playing, as Plasma's lock screen shows it (plasma-desktop v6.8.4,
// desktoppackage/contents/lockscreen/MediaControls.qml, whose lines the comments here
// name): a cover as high as the row, and the title over the artist beside it. The row has
// no background on the lock screen and none here. Its buttons are left out, because Issun
// can't control what plays. The cover has Issun's hairline, and without one the plain
// square stands in its place.
import QtQuick
import QtQuick.Layouts
import QtQuick.Controls as QQC2
import org.kde.kirigami as Kirigami

Item {
    id: row

    // :17
    implicitHeight: Kirigami.Units.gridUnit * 3

    RowLayout {
        anchors {
            top: parent.top
            bottom: parent.bottom
            horizontalCenter: parent.horizontalCenter
        }
        // As wide as the page's cards, and as far from a narrow window's edges as their
        // headings are.
        width: Math.min(Kirigami.Units.gridUnit * 30, row.width - 2 * (Kirigami.Units.largeSpacing + Kirigami.Units.smallSpacing))
        spacing: 0

        Cover {
            source: issun.coverUrl
            Layout.preferredWidth: height
            Layout.fillHeight: true
        }

        // :42
        Item {
            implicitWidth: Kirigami.Units.smallSpacing
        }

        ColumnLayout {
            Layout.fillWidth: true
            spacing: 0

            // :51
            QQC2.Label {
                Layout.fillWidth: true
                elide: Text.ElideRight
                font.pointSize: Kirigami.Theme.defaultFont.pointSize + 1
                maximumLineCount: 1
                // The lock screen's own words when nothing plays.
                text: issun.trackTitle || "No media playing"
                textFormat: Text.PlainText
                wrapMode: Text.NoWrap
            }

            // :65, with the opacity of Plasma's DescriptiveLabel.
            QQC2.Label {
                Layout.fillWidth: true
                visible: text.length > 0
                opacity: 0.75
                elide: Text.ElideRight
                font.pointSize: Kirigami.Theme.smallFont.pointSize + 1
                maximumLineCount: 1
                text: issun.trackArtist
                textFormat: Text.PlainText
                wrapMode: Text.NoWrap
            }
        }
    }
}
