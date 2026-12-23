// A cover, square, at KDE's large icon size, with a hairline round its edge in the
// color Kirigami draws its separators and frames with. With no cover, a plain
// square in the same place, with no hairline, because it isn't a picture (global
// CLAUDE.md, the exception for pictures).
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

        anchors.fill: parent
        source: cover.source
        visible: status === Image.Ready
        asynchronous: true
        fillMode: Image.PreserveAspectCrop
        sourceSize.width: width * Screen.devicePixelRatio
        sourceSize.height: height * Screen.devicePixelRatio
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
