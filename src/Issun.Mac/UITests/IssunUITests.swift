import AppKit
import XCTest

/// Runs Issun on its demo, the receiver's made-up data, and saves pictures of the
/// setup window, the menu, each pane of the settings window and the About window.
/// run-mode.sh runs it once in each appearance. The menu's song comes from the
/// receiver, so a menu without it means the receiver inside the app didn't run.
final class IssunUITests: LabTestCase {
    /// The demo's songs, from the workflow, which passes them on as the app's.
    private var songs: String? {
        ProcessInfo.processInfo.environment["ISSUN_DEMO_SONGS"]
    }

    /// Issun on its demo. -setupShown overrides the saved setting for this launch only.
    private func launch(setupShown: Bool, tailscale: Int) -> XCUIApplication {
        let app = XCUIApplication()
        app.launchArguments = ["--demo", "--demo-phase", "0", "--demo-tailscale", String(tailscale),
                               "-setupShown", setupShown ? "YES" : "NO"]
        if let songs {
            app.launchEnvironment["ISSUN_DEMO_SONGS"] = songs
        }
        app.launch()
        return app
    }

    /// Clicks the toolbar button for a settings pane and waits until the window,
    /// which takes the pane's title, has resized to it.
    private func choosePane(_ window: XCUIElement, _ pane: String) -> Bool {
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

    /// Opens the menu bar extra's menu and saves a picture of it. Nil, with the
    /// test failed, when the status item or its menu doesn't appear.
    private func openMenu(_ app: XCUIApplication, _ name: String) -> (item: XCUIElement, menu: XCUIElement, titles: [String])? {
        let item = app.statusItems.firstMatch
        guard appears(item) else {
            save(XCUIScreen.main.screenshot(), "no-status-item-screen")
            XCTFail("no status item")
            return nil
        }
        // The receiver needs a moment to start and send its first snapshot,
        // and the demo's phone checks in as it starts.
        sleep(3)
        item.click()
        let menu = item.menus.firstMatch
        guard appears(menu, timeout: 5) else {
            XCTFail("no menu")
            return nil
        }
        // A menu fades in, which changes no frame that settle() could wait on.
        usleep(500_000)
        let titles = menu.menuItems.allElementsBoundByIndex.map(\.title)
        log("\(name) items: \(titles)")
        save(XCUIScreen.main.screenshot(), name + "-screen")
        return (item: item, menu: menu, titles: titles)
    }

    /// Chooses Settings… in the menu and waits for its window to settle. Nil,
    /// with the test failed, when either is missing.
    private func openSettings(from menu: XCUIElement, of app: XCUIApplication) -> XCUIElement? {
        guard chooseSettings(in: menu, of: app, "issun") else {
            XCTFail("no Settings… in the menu")
            return nil
        }
        let window = app.windows.firstMatch
        guard appears(window) else {
            save(XCUIScreen.main.screenshot(), "no-window-screen")
            XCTFail("no settings window")
            return nil
        }
        settle(window)
        return window
    }

    /// The first run's setup window, with Tailscale's Funnel off, as on a Mac
    /// that has Tailscale but hasn't set up Funnel yet.
    func testSetup() {
        log("setup: songs \(songs ?? "none")")
        let app = launch(setupShown: false, tailscale: 2)
        defer { app.terminate() }
        let window = app.windows["Set Up Issun"]
        guard appears(window) else {
            saveText(app.debugDescription, "setup-missing-tree")
            XCTFail("no setup window")
            return
        }
        // The receiver's first snapshot fills the window in.
        _ = appears(window.buttons["Check Again"])
        settle(window)
        saveWindow(window, "setup")

        // Done closes setup, and Issun goes on running in the menu bar.
        window.buttons["Done"].click()
        let end = Date().addingTimeInterval(5)
        while window.exists && Date() < end {
            usleep(100_000)
        }
        XCTAssertFalse(window.exists, "Done didn't close setup")
        XCTAssertNotEqual(app.state, .notRunning, "Issun quit when setup closed")
    }

    /// With Funnel off, the menu's line for it and the General pane's row, with
    /// Turn On Funnel, as on a Mac that has Tailscale but hasn't set up Funnel yet.
    func testProblem() {
        let app = launch(setupShown: true, tailscale: 2)
        defer { app.terminate() }
        guard let opened = openMenu(app, "menu-problem") else { return }
        XCTAssertTrue(opened.titles.contains("Tailscale: Funnel Is Off"), "the menu has no line for Funnel: \(opened.titles)")

        guard let window = openSettings(from: opened.menu, of: app) else { return }
        if choosePane(window, "General") {
            XCTAssertTrue(window.buttons["Turn On Funnel"].exists, "General has no Turn On Funnel")
            saveWindow(window, "settings-general-problem")
        }
        window.typeKey("w", modifierFlags: .command)
    }

    /// The listing's pictures, of the whole screen as the Mac App Store's are:
    /// setup with its QR code showing, then the menu open over the Source pane.
    /// The workflow sets the desktop picture and a 16:10 screen first.
    func testListing() {
        let screen = NSScreen.main
        log("listing: screen \(NSStringFromRect(screen?.frame ?? .zero)), scale \(screen?.backingScaleFactor ?? 0)")
        let first = launch(setupShown: false, tailscale: 3)
        let setup = first.windows["Set Up Issun"]
        // The QR code's Show is the window's first, above the key's.
        let showCode = setup.buttons["Show"].firstMatch
        if appears(setup), appears(showCode) {
            showCode.click()
            settle(setup)
            log("listing: setup window at \(NSStringFromRect(setup.frame))")
            // centered across the screen, and the endpoint in its field once the receiver reports
            if let screen {
                XCTAssertEqual(setup.frame.midX, screen.frame.midX, accuracy: 1, "the setup window isn't centered")
            }
            let field = setup.textFields.firstMatch
            let filled = XCTNSPredicateExpectation(predicate: NSPredicate(format: "value BEGINSWITH 'https://'"), object: field)
            if XCTWaiter.wait(for: [filled], timeout: 10) != .completed {
                XCTFail("setup's endpoint field holds \"\(field.value ?? "nothing")\" after 10 s")
            }
            log("listing: setup's endpoint field holds \"\(field.value ?? "nothing")\"")
            save(XCUIScreen.main.screenshot(), "listing-setup-screen")
        } else {
            saveText(first.debugDescription, "listing-setup-tree")
            log("listing: no setup window with a Show button")
        }
        first.terminate()

        let app = launch(setupShown: true, tailscale: 3)
        defer { app.terminate() }
        guard let opened = openMenu(app, "listing-menu"),
              let window = openSettings(from: opened.menu, of: app)
        else { return }
        if choosePane(window, "Source") {
            let show = window.buttons["Show"].firstMatch
            if show.exists {
                show.click()
                settle(window)
            } else {
                log("no Show button in Source")
            }
        }
        log("listing: settings window at \(NSStringFromRect(window.frame))")
        opened.item.click()
        if appears(opened.menu, timeout: 5) {
            // A menu fades in, as in openMenu.
            usleep(500_000)
            save(XCUIScreen.main.screenshot(), "listing-screen")
            opened.menu.typeKey(.escape, modifierFlags: [])
        } else {
            log("listing: the menu didn't open over the settings window")
        }
        // The pane people saw last opens next time, so the next run starts on General.
        _ = choosePane(window, "General")
        window.typeKey("w", modifierFlags: .command)
    }

    /// The menu, then each pane of the settings window, then About Issun.
    func testMenuAndSettings() {
        let screen = NSScreen.main
        log("start: out \(out.path), screen \(NSStringFromRect(screen?.frame ?? .zero)), scale \(screen?.backingScaleFactor ?? 0), songs \(songs ?? "none")")
        let app = launch(setupShown: true, tailscale: 3)
        defer { app.terminate() }
        guard let opened = openMenu(app, "menu") else { return }
        let titles = opened.titles
        saveText(app.debugDescription, "menu-tree")
        // The demo's first phase plays a song, "title · artist" in the menu.
        XCTAssertTrue(titles.contains { $0.contains(" · ") },
                      "the menu has no song from the receiver: \(titles)")
        // With Tailscale's demo all on, nothing is wrong, so no problem shows.
        XCTAssertFalse(titles.contains { $0.hasPrefix("Discord:") || $0.hasPrefix("Receiver:") || $0.hasPrefix("Tailscale:") },
                       "the menu shows a problem with nothing wrong: \(titles)")

        guard let window = openSettings(from: opened.menu, of: app) else { return }
        for pane in ["General", "Source", "Diagnostics"] where choosePane(window, pane) {
            saveWindow(window, "settings-" + pane.lowercased())
        }
        // The QR code without its blur. Its Show is the pane's first, above the key's.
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
        // The pane people saw last opens next time, so the next run starts on General.
        _ = choosePane(window, "General")
        window.typeKey("w", modifierFlags: .command)
        sleep(1)
        // Build 230 quit when its settings window closed.
        guard app.state != .notRunning else {
            XCTFail("Issun quit when Settings closed")
            return
        }

        // About Issun shows the app icon as macOS draws it.
        opened.item.click()
        let about = opened.menu.menuItems["About Issun"]
        guard appears(about, timeout: 5) else {
            XCTFail("no About Issun in the menu")
            return
        }
        about.click()
        let panel = app.windows.firstMatch
        if appears(panel) {
            settle(panel)
            saveWindow(panel, "about")
        } else {
            log("no About window")
        }
    }
}
