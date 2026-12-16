import AppKit
import XCTest

/// Opens Issun's menu and saves the screen with it open, then chooses Settings…
/// and saves each pane of the window it opens. Then saves the settings windows of
/// two of Apple's own apps, Terminal and Calendar, as references for the panes.
/// run-mode.sh runs it once in each appearance.
final class MockupUITests: LabTestCase {
    /// Clicks the toolbar button for a settings pane and waits until the window,
    /// which takes the pane's title, has resized to it.
    private func choosePane(_ window: XCUIElement, _ pane: String) -> Bool {
        // Runs 49772134193 and 49774634306 found every pane's button here.
        let button = window.toolbars.buttons[pane]
        guard button.exists else {
            log("no button for pane \(pane)")
            return false
        }
        button.click()
        let end = Date().addingTimeInterval(10)
        while window.title != pane && Date() < end {
            usleep(100_000)
        }
        settle(window)
        return true
    }

    /// The menu, then the settings window's panes.
    private func captureIssun() {
        let app = XCUIApplication()
        app.launch()
        defer { app.terminate() }
        // Its tree names the status item MenuBarIcon, after its image (run 49766887949).
        let item = app.statusItems.firstMatch
        guard appears(item) else {
            log("no status item")
            save(XCUIScreen.main.screenshot(), "no-status-item-screen")
            return
        }
        saveText(app.debugDescription, "launch-tree")
        log("status item frame \(NSStringFromRect(item.frame))")
        item.click()
        let menu = item.menus.firstMatch
        guard appears(menu, timeout: 5) else {
            log("no menu")
            return
        }
        // A menu fades in, which changes no frame that settle() could wait on.
        usleep(500_000)
        log("menu frame \(NSStringFromRect(menu.frame))")
        save(XCUIScreen.main.screenshot(), "menu-screen")
        saveText(app.debugDescription, "menu-tree")
        // The status item's own Settings…: the app's hidden App menu has one too,
        // and run 49766887949's query, not limited to this menu, found both.
        guard chooseSettings(in: menu, of: app, "issun") else { return }
        let window = app.windows.firstMatch
        guard appears(window) else {
            log("no settings window")
            save(XCUIScreen.main.screenshot(), "no-window-screen")
            return
        }
        settle(window)
        save(XCUIScreen.main.screenshot(), "settings-screen")
        for pane in ["General", "Source", "Diagnostics"] {
            if choosePane(window, pane) {
                saveWindow(window, "settings-" + pane.lowercased())
            }
        }
        // The QR code without its blur, to see its colors. Its Show is the
        // pane's first, above the key's.
        if choosePane(window, "Source") {
            let show = window.buttons["Show"].firstMatch
            if show.exists {
                show.click()
                settle(window)
                saveWindow(window, "settings-source-shown")
            } else {
                log("no Show button in Source")
            }
        }
    }

    func testMockup() {
        let screen = NSScreen.main
        log("start: out \(out.path), screen \(NSStringFromRect(screen?.frame ?? .zero)), scale \(screen?.backingScaleFactor ?? 0)")
        captureIssun()
        captureSettings(ofApp: "com.apple.Terminal", "terminal")
        captureSettings(ofApp: "com.apple.iCal", "calendar")
        log("done")
    }
}
