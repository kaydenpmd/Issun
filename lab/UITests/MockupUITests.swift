import AppKit
import XCTest

/// Opens Issun's menu and saves the screen with it open, then chooses Settings…
/// and saves each pane of the window it opens. Then opens the settings windows of
/// two of Apple's own apps, Terminal and Calendar, and saves them as references
/// for the panes. run-mode.sh runs it once in each appearance.
final class MockupUITests: XCTestCase {
    // The runner is sandboxed. Its own tmp folder is the one place it can write.
    private let out = URL(fileURLWithPath: NSTemporaryDirectory())
    private let mode = ProcessInfo.processInfo.environment["LAB_MODE"] ?? "unknown"

    private func log(_ text: String) {
        let line = String(format: "%.3f %@ %@\n", Date().timeIntervalSince1970, mode, text)
        let url = out.appendingPathComponent("events.txt")
        if let handle = try? FileHandle(forWritingTo: url) {
            handle.seekToEndOfFile()
            handle.write(Data(line.utf8))
            try? handle.close()
        } else {
            try? line.write(to: url, atomically: false, encoding: .utf8)
        }
    }

    private func save(_ shot: XCUIScreenshot, _ name: String) {
        let file = "\(mode)-\(name).png"
        do {
            try shot.pngRepresentation.write(to: out.appendingPathComponent(file))
            log("saved \(file)")
        } catch {
            log("couldn't save \(file): \(error)")
        }
        let attachment = XCTAttachment(screenshot: shot)
        attachment.name = file
        attachment.lifetime = .keepAlways
        add(attachment)
    }

    private func saveText(_ text: String, _ name: String) {
        try? text.write(to: out.appendingPathComponent("\(mode)-\(name).txt"), atomically: false, encoding: .utf8)
    }

    private func saveWindow(_ window: XCUIElement, _ name: String) {
        log("window \(name): frame \(NSStringFromRect(window.frame)), title \"\(window.title)\"")
        save(window.screenshot(), name + "-window")
        saveText(window.debugDescription, name + "-tree")
    }

    /// Clicks the toolbar button for a settings pane, trying each kind of element
    /// it may be, since none of the runs so far has shown which.
    private func choosePane(_ window: XCUIElement, _ pane: String) -> Bool {
        let candidates = [window.toolbars.buttons[pane], window.toolbarButtons[pane], window.radioButtons[pane], window.buttons[pane]]
        for (index, button) in candidates.enumerated() where button.exists {
            log("pane \(pane) found by query \(index)")
            button.click()
            sleep(2)
            return true
        }
        log("no button for pane \(pane)")
        return false
    }

    /// The menu, then the settings window's panes.
    private func captureIssun() {
        let app = XCUIApplication()
        app.launch()
        sleep(3)
        defer {
            app.terminate()
            sleep(2)
        }
        saveText(app.debugDescription, "launch-tree")
        // Its tree names the status item MenuBarIcon, after its image (run 49766887949).
        let item = app.statusItems.firstMatch
        guard item.waitForExistence(timeout: 10) else {
            log("no status item")
            save(XCUIScreen.main.screenshot(), "no-status-item-screen")
            return
        }
        log("status item frame \(NSStringFromRect(item.frame))")
        item.click()
        sleep(2)
        let menu = item.menus.firstMatch
        log("menu exists \(menu.exists), frame \(NSStringFromRect(menu.frame))")
        save(XCUIScreen.main.screenshot(), "menu-screen")
        saveText(app.debugDescription, "menu-tree")
        // The status item's own Settings…: the app's hidden App menu has one too,
        // and run 49766887949's query, not limited to this menu, found both.
        let settings = menu.menuItems["Settings…"]
        guard settings.exists else {
            log("no Settings… in the menu")
            app.typeKey(.escape, modifierFlags: [])
            return
        }
        settings.click()
        let window = app.windows.firstMatch
        guard window.waitForExistence(timeout: 10) else {
            log("no settings window")
            save(XCUIScreen.main.screenshot(), "no-window-screen")
            return
        }
        sleep(2)
        save(XCUIScreen.main.screenshot(), "settings-screen")
        for pane in ["General", "Source", "Diagnostics"] {
            if choosePane(window, pane) {
                saveWindow(window, "settings-" + pane.lowercased())
            }
        }
    }

    /// Opens one of Apple's apps, chooses Settings… in its app menu, and saves
    /// every window it has, the settings window among them.
    private func captureReference(_ bundle: String, _ name: String, appMenu: String) {
        let app = XCUIApplication(bundleIdentifier: bundle)
        app.launch()
        sleep(5)
        // Command-Comma opened nothing in Terminal in run 49772134193, so the test
        // chooses the menu item.
        let menu = app.menuBars.menuBarItems[appMenu]
        if menu.exists {
            menu.click()
            sleep(1)
            let settings = menu.menuItems["Settings…"]
            if settings.exists {
                settings.click()
            } else {
                log("\(name): no Settings… in the \(appMenu) menu")
                app.typeKey(.escape, modifierFlags: [])
            }
        } else {
            log("\(name): no \(appMenu) menu, trying Command-Comma")
            app.typeKey(",", modifierFlags: .command)
        }
        sleep(3)
        let windows = app.windows.allElementsBoundByIndex
        log("\(name): \(windows.count) windows")
        for (index, window) in windows.enumerated() {
            saveWindow(window, "\(name)-\(index)")
        }
        save(XCUIScreen.main.screenshot(), name + "-screen")
        app.terminate()
        sleep(2)
    }

    func testMockup() {
        continueAfterFailure = true
        let screen = NSScreen.main
        log("start: out \(out.path), screen \(NSStringFromRect(screen?.frame ?? .zero)), scale \(screen?.backingScaleFactor ?? 0)")
        captureIssun()
        captureReference("com.apple.Terminal", "terminal", appMenu: "Terminal")
        captureReference("com.apple.iCal", "calendar", appMenu: "Calendar")
        log("done")
    }
}
