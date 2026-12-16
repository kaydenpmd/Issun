import AppKit
import XCTest

/// Opens Issun's menu and its settings window and saves pictures of both: the
/// whole screen with the menu open, then the window scrolled a step at a time
/// from the top to the bottom, once as it opens and once with Diagnostics and Log
/// open. run-mode.sh runs it once in each appearance.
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

    /// The menu bar extra. MenuBarExtra("Issun", ...) gives its status item the title Issun.
    private func statusItem(_ app: XCUIApplication) -> XCUIElement? {
        let candidates = [app.statusItems["Issun"], app.menuBars.statusItems["Issun"], app.statusItems.firstMatch]
        for (index, item) in candidates.enumerated() where item.waitForExistence(timeout: index == 0 ? 10 : 2) {
            log("status item found by query \(index), frame \(NSStringFromRect(item.frame))")
            return item
        }
        log("no status item")
        return nil
    }

    /// Clicks the menu bar extra, saves the screen with its menu open when asked,
    /// then chooses Settings… and returns the window it opens.
    private func openSettings(_ app: XCUIApplication, savingMenuAs name: String?) -> XCUIElement? {
        saveText(app.debugDescription, (name ?? "expanded") + "-launch-tree")
        if let item = statusItem(app) {
            item.click()
            sleep(2)
            let menu = item.menus.firstMatch
            log("menu exists \(menu.exists), frame \(NSStringFromRect(menu.frame))")
            if let name {
                save(XCUIScreen.main.screenshot(), name + "-screen")
                saveText(app.debugDescription, name + "-tree")
            }
            // The status item's own Settings…: the app's hidden App menu has one too,
            // and run 49766887949's query, not limited to this menu, found both.
            let settings = menu.menuItems["Settings…"]
            if settings.exists {
                settings.click()
            } else {
                log("no Settings… in the menu")
                app.typeKey(.escape, modifierFlags: [])
            }
        }
        let window = app.windows.firstMatch
        if window.waitForExistence(timeout: 10) {
            sleep(2)
            return window
        }
        log("no window after Settings…, trying Command-Comma")
        app.activate()
        app.typeKey(",", modifierFlags: .command)
        if window.waitForExistence(timeout: 10) {
            sleep(2)
            return window
        }
        log("no window at all")
        save(XCUIScreen.main.screenshot(), (name ?? "expanded") + "-no-window-screen")
        return nil
    }

    private func saveWindow(_ window: XCUIElement, _ name: String) {
        log("window \(name): frame \(NSStringFromRect(window.frame)), title \"\(window.title)\"")
        save(window.screenshot(), name + "-window")
        save(XCUIScreen.main.screenshot(), name + "-screen")
    }

    /// Saves the window from the top, then scrolls a step at a time until the
    /// window's tree stops changing, which is the bottom.
    private func scrollThrough(_ window: XCUIElement, _ page: String) {
        saveWindow(window, page + "-00")
        saveText(window.debugDescription, page + "-00-tree")
        let view = window.scrollViews.firstMatch
        log("scroll view exists \(view.exists), frame \(NSStringFromRect(view.frame))")
        guard view.exists else { return }
        var sign: CGFloat = -1
        var last = window.debugDescription
        for step in 1...12 {
            view.scroll(byDeltaX: 0, deltaY: sign * 400)
            sleep(1)
            var now = window.debugDescription
            if now == last && step == 1 {
                sign = -sign
                log("\(page): no movement, trying the other direction")
                view.scroll(byDeltaX: 0, deltaY: sign * 400)
                sleep(1)
                now = window.debugDescription
            }
            if now == last {
                log("\(page): the end after \(step - 1) steps")
                return
            }
            last = now
            let name = String(format: "%@-%02d", page, step)
            saveWindow(window, name)
            saveText(now, name + "-tree")
        }
    }

    func testMockup() {
        continueAfterFailure = true
        let screen = NSScreen.main
        log("start: out \(out.path), screen \(NSStringFromRect(screen?.frame ?? .zero)), scale \(screen?.backingScaleFactor ?? 0)")

        let app = XCUIApplication()
        app.launch()
        sleep(3)
        if let window = openSettings(app, savingMenuAs: "menu") {
            scrollThrough(window, "window")
        }
        app.terminate()
        sleep(2)

        let expanded = XCUIApplication()
        expanded.launchArguments = ["--expand"]
        expanded.launch()
        sleep(3)
        if let window = openSettings(expanded, savingMenuAs: nil) {
            scrollThrough(window, "expanded")
        }
        expanded.terminate()
        log("done")
    }
}
