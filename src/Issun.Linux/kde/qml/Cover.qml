// A cover in a square, with a hairline round its edge in the color Kirigami draws its
// separators and frames with. Its corners are square, as in Plasma's media player and on
// its lock screen. One that isn't square shows whole, in the middle of the square, as
// both show it, with its hairline at its own edges. With no cover, a plain square in the
// same place, with no hairline, because it isn't a picture (global CLAUDE.md, the
// exception for pictures).
import QtQuick
import org.kde.kirigami as Kirigami

Item {
    id: cover

    property url source
    // A cover that fails, or isn't whole after 15 seconds, is asked for again after a
    // minute, as on Windows and GNOME. Only the test sets other times.
    property int timeLimit: 15000
    property int retryAfter: 60000
    // The cover that failed, for that minute.
    property string failed
    // The picture as it's drawn, and whether there is one.
    readonly property alias picture: image
    readonly property bool ready: image.status === Image.Ready

    // A length in points that's a whole number of the screen's pixels.
    function whole(length) {
        return Math.round(length * Screen.devicePixelRatio) / Screen.devicePixelRatio;
    }

    function fail(reason) {
        issun.log(`[ui] couldn't load the cover from ${String(cover.source).split("?")[0].slice(0, 80)}${reason}`);
        cover.failed = String(cover.source);
        retry.restart();
    }

    implicitWidth: Kirigami.Units.iconSizes.large
    implicitHeight: Kirigami.Units.iconSizes.large
    Accessible.role: Accessible.Graphic
    Accessible.name: "Cover"

    Timer {
        id: limit
        interval: cover.timeLimit
        onTriggered: {
            if (image.status === Image.Loading)
                cover.fail(`: it isn't whole after ${cover.timeLimit / 1000} s`);
        }
    }

    Timer {
        id: retry
        interval: cover.retryAfter
        onTriggered: cover.failed = ""
    }

    Rectangle {
        anchors.fill: parent
        color: Kirigami.Theme.alternateBackgroundColor
        visible: !cover.ready
    }

    // Qt shrinks the picture for the size asked for as it loads it, as it does for Plasma's
    // Media Player (plasma-workspace v6.8.4, applets/mediacontroller/AlbumArtStackView.qml:55).
    // Plasma's fillMode, PreserveAspectFit (:165), has Qt load a picture that covers the
    // item, which the graphics card then shrinks again to fit. It also places the picture at
    // a point that's cut down to a whole number (qquickimage.cpp, updatePaintNode()), where
    // the hairline of one that isn't square missed its edge by up to a point. Here the item
    // has the picture's own shape, so the picture is loaded at the size it's drawn at.
    Image {
        id: image

        readonly property real fit: implicitWidth && Math.min(cover.width / implicitWidth, cover.height / implicitHeight)

        x: cover.whole((cover.width - width) / 2)
        y: cover.whole((cover.height - height) / 2)
        width: cover.whole(implicitWidth * fit)
        height: cover.whole(implicitHeight * fit)
        source: String(cover.source) === cover.failed ? "" : cover.source
        sourceSize: Qt.size(cover.width * Screen.devicePixelRatio, cover.height * Screen.devicePixelRatio)
        asynchronous: true
        onSourceChanged: limit.restart()
        onStatusChanged: {
            // With a size asked for, sourceSize only repeats it. The implicit size is the
            // loaded picture's own.
            if (status === Image.Ready)
                issun.log(`[ui] loaded the cover, ${implicitWidth} by ${implicitHeight} px`);
            else if (status === Image.Error)
                cover.fail("");
        }
    }

    // The hairline, at the picture's own edges.
    Rectangle {
        anchors.fill: image
        visible: cover.ready
        color: "transparent"
        // Kirigami.Separator's own color.
        border.color: Kirigami.ColorUtils.linearInterpolation(Kirigami.Theme.backgroundColor, Kirigami.Theme.textColor, Kirigami.Theme.frameContrast)
    }
}
