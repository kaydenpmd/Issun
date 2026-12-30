// What's playing, as the popup of Plasma's Media Player widget shows it (plasma-workspace
// v6.8.4, applets/mediacontroller/ExpandedRepresentation.qml, whose lines the comments
// here name): the cover at the left, the title, the artist and the album beside it, and a
// darkened, blurred copy of the cover behind them. The popup's seek bar and its buttons
// are left out, because Issun can't control what plays. The cover has Issun's hairline, and
// without one the plain square stands in its place, where Plasma has the player's icon.
import QtQuick
import QtQuick.Layouts
import Qt5Compat.GraphicalEffects
import org.kde.kirigami as Kirigami
import org.kde.kirigamiaddons.formcard as FormCard

FormCard.FormCard {
    id: card

    Item {
        id: popup

        // Plasma draws the copy of the cover only with a GPU, and white text only on the
        // copy (:36, :239, :339).
        readonly property bool backed: cover.ready && GraphicsInfo.api !== GraphicsInfo.Software
        readonly property color textColor: backed ? "white" : Kirigami.Theme.textColor

        Layout.fillWidth: true
        // The popup's margin at its sides (:280, :281), above and below the cover too.
        implicitHeight: cover.height + 2 * Kirigami.Units.gridUnit

        // The copy (:230 to :274), scaled to fill the card. The texture then gives it the
        // card's corners.
        Item {
            id: copy
            anchors.fill: parent

            ShaderEffectSource {
                readonly property real factor: cover.ready ? Math.max(copy.width / cover.picture.width, copy.height / cover.picture.height) : 1

                anchors.centerIn: parent
                width: Math.round(cover.picture.width * factor)
                height: Math.round(cover.picture.height * factor)
                sourceItem: cover.picture
                layer.enabled: true
                layer.effect: HueSaturation {
                    cached: true
                    lightness: -0.5
                    saturation: 0.9
                    layer.enabled: true
                    layer.effect: FastBlur {
                        cached: true
                        radius: 128
                        transparentBorder: false
                    }
                }
            }
        }

        ShaderEffectSource {
            id: copyTexture
            sourceItem: copy
            hideSource: true
        }

        Kirigami.ShadowedTexture {
            anchors.fill: parent
            visible: popup.backed
            source: copyTexture
            radius: card.cardWidthRestricted ? Kirigami.Units.cornerRadius : 0
        }

        Cover {
            id: cover

            source: issun.coverUrl
            // The hairline in the color it has on a dark background, where the copy is.
            Kirigami.Theme.inherit: false
            Kirigami.Theme.colorSet: popup.backed ? Kirigami.Theme.Complementary : Kirigami.Theme.View

            anchors {
                left: parent.left
                leftMargin: Kirigami.Units.gridUnit
                verticalCenter: parent.verticalCenter
            }
            // The size it has in the popup that opens from the system tray, 193 px: the left
            // half, less the margin and half the gap (:284 to :293), of a popup 24 grid units
            // wide (applets/systemtray/qml/ExpandedRepresentation.qml:21) with 4 px more at
            // each side.
            width: Kirigami.Units.gridUnit * 10.5 + Kirigami.Units.smallSpacing
            height: width
            // The popup's cover is loaded for the whole height of the content, 319 px with
            // Plasma's grid unit of 18, and has more detail for it than one loaded for its
            // own size.
            loadHeight: Kirigami.Units.gridUnit * 319 / 18
        }

        // The details column (:320 to :387).
        ColumnLayout {
            anchors {
                top: parent.top
                bottom: parent.bottom
                left: cover.right
                leftMargin: Kirigami.Units.gridUnit
                right: parent.right
                rightMargin: Kirigami.Units.gridUnit
            }

            Item {
                Layout.fillHeight: true
            }

            Kirigami.Heading {
                level: 1
                color: popup.textColor
                textFormat: Text.PlainText
                wrapMode: Text.Wrap
                fontSizeMode: Text.VerticalFit
                elide: Text.ElideRight
                // The widget's own words when nothing plays.
                text: issun.trackTitle || "No media playing"
                Layout.fillWidth: true
                Layout.maximumHeight: Kirigami.Units.gridUnit * 5
            }

            Kirigami.Heading {
                level: 2
                visible: text.length > 0
                color: popup.textColor
                textFormat: Text.PlainText
                wrapMode: Text.Wrap
                fontSizeMode: Text.VerticalFit
                elide: Text.ElideRight
                text: issun.trackArtist
                Layout.fillWidth: true
                Layout.maximumHeight: Kirigami.Units.gridUnit * 2
            }

            Kirigami.Heading {
                level: 3
                opacity: 0.75
                visible: text.length > 0
                color: popup.textColor
                textFormat: Text.PlainText
                wrapMode: Text.Wrap
                fontSizeMode: Text.VerticalFit
                elide: Text.ElideRight
                text: issun.trackAlbum
                Layout.fillWidth: true
                Layout.maximumHeight: Kirigami.Units.gridUnit * 2
            }

            Item {
                Layout.fillHeight: true
            }
        }
    }
}
