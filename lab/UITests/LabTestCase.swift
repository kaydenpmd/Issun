import AppKit
import XCTest

/// What a Mac UI test lab needs: a log, pictures and accessibility trees saved
/// where run-mode.sh copies them from, waits that end as soon as the screen is
/// ready, and Apple's own settings windows saved as references. From the design
/// library's template macos-ui-test-lab. Every lab keeps this file as the template
/// has it, so a fix goes to the template and to each lab's copy.
class LabTestCase: XCTestCase {
    // The runner is sandboxed. Its own tmp folder is the one place it can write.
    let out = URL(fileURLWithPath: NSTemporaryDirectory())
    // run-mode.sh sets TEST_RUNNER_LAB_MODE, which the test sees as LAB_MODE.
    let mode = ProcessInfo.processInfo.environment["LAB_MODE"] ?? "unknown"

    func log(_ text: String) {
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

    func save(_ shot: XCUIScreenshot, _ name: String) {
        let file = "\(mode)-\(name).png"
        do {
            try shot.pngRepresentation.write(to: out.appendingPathComponent(file))
            log("saved \(file)")
        } catch {
            log("couldn't save \(file): \(error)")
        }
    }

    func saveText(_ text: String, _ name: String) {
        try? text.write(to: out.appendingPathComponent("\(mode)-\(name).txt"), atomically: false, encoding: .utf8)
    }

    func saveWindow(_ window: XCUIElement, _ name: String) {
        log("window \(name): frame \(NSStringFromRect(window.frame)), title \"\(window.title)\"")
        save(window.screenshot(), name + "-window")
        saveText(window.debugDescription, name + "-tree")
    }

    /// Whether the element is there now or comes within the timeout.
    /// waitForExistence first looks after about a second, even for an element
    /// that's already there (run 49772134193).
    func appears(_ element: XCUIElement, timeout: TimeInterval = 10) -> Bool {
        element.exists || element.waitForExistence(timeout: timeout)
    }

    /// Waits until the window's frame stops changing, so a picture doesn't catch
    /// it opening or resizing.
    func settle(_ window: XCUIElement, timeout: TimeInterval = 10) {
        var last = window.frame
        let end = Date().addingTimeInterval(timeout)
        while Date() < end {
            usleep(250_000)
            let frame = window.frame
            if frame == last { return }
            last = frame
        }
        log("window \"\(window.title)\" still moving after \(Int(timeout)) s")
    }

    /// Clicks Settings… in a menu that's open. When the menu has none, logs the
    /// items it has and closes it.
    func chooseSettings(in menu: XCUIElement, of app: XCUIApplication, _ name: String) -> Bool {
        // Terminal 2.15's item reads "Settings" to the test, with no ellipsis
        // (run 49777718177).
        let named = NSPredicate(format: "title IN %@", ["Settings…", "Settings"])
        let settings = menu.menuItems.matching(named).firstMatch
        guard appears(settings, timeout: 5) else {
            let titles = menu.menuItems.allElementsBoundByIndex.map(\.title)
            log("\(name): no Settings… in the menu, which has \(titles)")
            app.typeKey(.escape, modifierFlags: [])
            return false
        }
        settings.click()
        return true
    }

    /// Opens one of Apple's apps, chooses Settings… in its app menu, and saves
    /// every window it then has, the settings window among them, and the screen.
    func captureSettings(ofApp bundle: String, _ name: String) {
        let app = XCUIApplication(bundleIdentifier: bundle)
        app.launch()
        // terminate() waits until the app has quit.
        defer { app.terminate() }
        // The app's own menu, after the Apple menu.
        let appMenu = app.menuBars.menuBarItems.element(boundBy: 1)
        guard appears(appMenu) else {
            log("\(name): no app menu")
            return
        }
        // Terminal 2.15's settings window was on screen but not among
        // app.windows (run 49778543732), so dialogs count as windows here.
        func count() -> Int { app.windows.count + app.dialogs.count }
        let before = count()
        appMenu.click()
        if chooseSettings(in: appMenu, of: app, name) {
            let end = Date().addingTimeInterval(10)
            while count() == before && Date() < end {
                usleep(100_000)
            }
        }
        let windows = app.windows.allElementsBoundByIndex + app.dialogs.allElementsBoundByIndex
        log("\(name): \(windows.count) windows")
        if windows.count == before {
            // The whole tree shows where a settings window went, if one opened.
            saveText(app.debugDescription, name + "-app-tree")
        }
        for (index, window) in windows.enumerated() {
            settle(window)
            saveWindow(window, "\(name)-\(index)")
        }
        save(XCUIScreen.main.screenshot(), name + "-screen")
    }
}
