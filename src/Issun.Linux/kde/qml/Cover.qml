// A cover in a square, with a hairline round its edge. Its size, its square corners and its
// scaling are those of the popup of Plasma's Media Player (plasma-workspace v6.8.4,
// applets/mediacontroller/). One that isn't square shows whole, in the middle of the square,
// as in the popup, with its hairline at its own edges. With no cover, a plain square in the
// same place, with no hairline, because it isn't a picture (global CLAUDE.md, the exception
// for pictures).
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
    // The screen's pixels for each point. Screen.devicePixelRatio is a whole number on
    // Wayland, 2 at 150% (qtwayland 6.11.2, qwaylandscreen.cpp:192).
    readonly property real pixelRatio: Window.window?.devicePixelRatio ?? 1

    function fail(reason) {
        issun.log(`[ui] couldn't load the cover from ${String(cover.source).split("?")[0].slice(0, 80)}${reason}`);
        cover.failed = String(cover.source);
        retry.restart();
    }

    // 193 px, as in the popup that opens from the system tray: the left half, less the margin
    // and half the gap (ExpandedRepresentation.qml:284 to :293), of a popup 24 grid units wide
    // (applets/systemtray/qml/ExpandedRepresentation.qml:21) with 4 px more at each side. At
    // 150% that's 289.5 of the screen's pixels, and the popup's cover is 290 of them high.
    implicitWidth: Math.round((Kirigami.Units.gridUnit * 10.5 + Kirigami.Units.smallSpacing) * pixelRatio) / pixelRatio
    implicitHeight: implicitWidth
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

    // Qt loads the picture for the whole height of the popup's content, 319 px with Plasma's
    // grid unit of 18, and the graphics card draws that at the item's size, as in the popup
    // (AlbumArtStackView.qml:55, :165). A picture loaded for the item's own size has less
    // detail. PreserveAspectFit places a picture at a point that's cut down to a whole number
    // (qquickimage.cpp, updatePaintNode()), so the item has the picture's own shape, and the
    // hairline that fills the item covers the same pixels as the picture.
    Image {
        id: image

        readonly property real fit: implicitWidth && Math.min(cover.width / implicitWidth, cover.height / implicitHeight)

        x: (cover.width - width) / 2
        y: (cover.height - height) / 2
        width: implicitWidth * fit
        height: implicitHeight * fit
        source: String(cover.source) === cover.failed ? "" : cover.source
        sourceSize.height: Kirigami.Units.gridUnit * 319 / 18 * Screen.devicePixelRatio
        fillMode: Image.PreserveAspectFit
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

    // The hairline, one pixel of the screen wide, over the picture's outermost pixels. Its
    // color is Kirigami.Separator's wherever the background is behind it, and it lets a
    // cover show through, as on Windows and GNOME.
    Rectangle {
        anchors.fill: image
        visible: cover.ready
        color: "transparent"
        border {
            color: Qt.alpha(Kirigami.Theme.textColor, Kirigami.Theme.frameContrast)
            width: 1 / cover.pixelRatio
            // An aligned border thinner than half a point isn't drawn at all, which one pixel
            // is above 200% (qquickrectangle.cpp:61, Qt 6.11.2).
            pixelAligned: false
        }
    }
}
