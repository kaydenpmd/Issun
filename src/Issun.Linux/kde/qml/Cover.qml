// A cover in a square of KDE's large icon size, with a hairline round its edge in the
// color Kirigami draws its separators and frames with. One that isn't square shows
// whole, in the middle of the square, as Elisa and Plasma's media controller show it,
// with its corners and hairline at its own edges. With no cover, a plain square in the
// same place, with no hairline, because it isn't a picture (global CLAUDE.md, the
// exception for pictures).
import QtQuick
import org.kde.kirigami as Kirigami

Item {
    id: cover

    property url source

    implicitWidth: Kirigami.Units.iconSizes.large
    implicitHeight: Kirigami.Units.iconSizes.large
    Accessible.role: Accessible.Graphic
    Accessible.name: "Cover"

    Rectangle {
        anchors.fill: parent
        radius: Kirigami.Units.cornerRadius
        color: Kirigami.Theme.alternateBackgroundColor
        visible: image.status !== Image.Ready
    }

    Kirigami.ShadowedImage {
        id: image

        // The picture's width over its height.
        readonly property real shape: status === Image.Ready ? sourceSize.width / sourceSize.height : 1

        anchors.centerIn: parent
        width: Math.round(cover.width * Math.min(shape, 1))
        height: Math.round(cover.height / Math.max(shape, 1))
        source: cover.source
        visible: status === Image.Ready
        asynchronous: true
        // Trims what the rounding above leaves over, less than a point.
        fillMode: Image.PreserveAspectCrop
        // With no height asked for, -1, sourceSize reads back the loaded picture's own
        // (qquickimagebase.cpp, Qt 6.11). Setting sourceSize.width alone asks for 0.
        sourceSize: Qt.size(cover.width * Screen.devicePixelRatio, -1)
        radius: Kirigami.Units.cornerRadius
        border.width: 1
        // Kirigami.Separator's own color.
        border.color: Kirigami.ColorUtils.linearInterpolation(Kirigami.Theme.backgroundColor, Kirigami.Theme.textColor, Kirigami.Theme.frameContrast)
        onStatusChanged: {
            if (status === Image.Ready)
                issun.log(`[ui] loaded the cover, ${image.sourceSize.width} by ${image.sourceSize.height} px`);
            else if (status === Image.Error)
                issun.log(`[ui] couldn't load the cover from ${String(cover.source).split("?")[0].slice(0, 80)}`);
        }
    }
}
