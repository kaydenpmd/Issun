import AppKit
import XCTest

/// Runs Issun on its demo, the receiver's made-up data, and saves pictures of each
/// page of setup, the menu, each pane of the settings window and the About window.
/// run-mode.sh runs it once in each appearance. The menu's song comes from the
/// receiver, so a menu without it means the receiver inside the app didn't run.
final class IssunUITests: LabTestCase {
    /// Phase 6 of the demo's script plays "Ubiquitous", the song the Mac's pictures
    /// show, as Windows' show "Some Years" from phase 0.
    private static let demoPhase = 6

    /// An address too long for one line of the endpoint's field.
    private static let longAddress = "https://a-mac-with-quite-a-long-name-of-its-own.example-tailnet.ts.net/now-playing"

    /// Issun on its demo. -setupShown overrides the saved setting for this launch only.
    private func launch(setupShown: Bool, tailscale: Int, phase: Int = IssunUITests.demoPhase, sources: Int = 1) -> XCUIApplication {
        let app = XCUIApplication()
        app.launchArguments = ["--demo", "--demo-phase", String(phase), "--demo-tailscale", String(tailscale),
                               "--demo-sources", String(sources), "-setupShown", setupShown ? "YES" : "NO"]
        app.launch()
        return app
    }

    /// Where the text with these words is, once it's on show, and nil if it isn't in
    /// 10 seconds. It's looked for in a snapshot of the window, because XCTest runs a
    /// query inside the app, where it doesn't find a heading by its label, though the
    /// snapshot has the label (run 51510902695). A query by the words alone takes 128
    /// characters at most, and setup's descriptions are longer.
    private func frame(ofText words: String, in window: XCUIElement) -> CGRect? {
        guard appears(window) else { return nil }
        let end = Date().addingTimeInterval(10)
        repeat {
            var left = (try? window.snapshot()).map { [$0] } ?? []
            while let element = left.popLast() {
                if element.elementType == .staticText, element.label == words || element.value as? String == words {
                    return element.frame
                }
                left += element.children
            }
            usleep(200_000)
        } while Date() < end
        return nil
    }

    /// Whether a switch or a checkbox is on. Its value is a number or its digits.
    private func isOn(_ control: XCUIElement) -> Bool {
        let value = control.value
        return (value as? NSNumber)?.boolValue ?? (value as? String == "1")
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
        // A closed menu has its lines too. The first says "Starting…" until the
        // receiver sends its first snapshot, which has the demo's first check-in.
        let menu = item.menus.firstMatch
        let line = menu.menuItems.firstMatch
        let end = Date().addingTimeInterval(10)
        while (!line.exists || line.title == "Starting…") && Date() < end {
            usleep(100_000)
        }
        item.click()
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

    /// Checks the page of setup that's on show and saves a picture of it: its title
    /// and its description, its last row above the buttons, and its buttons in the
    /// window, with Back on every page but the first. The last page has no rows, and
    /// its two answers where the other pages have Continue.
    private func checkSetupPage(_ window: XCUIElement, _ page: SetupPage, last: XCUIElement? = nil) {
        XCTAssertNotNil(frame(ofText: page.title, in: window), "setup's \(page) page has no title")
        let explanation = frame(ofText: page.explanation, in: window)
        XCTAssertNotNil(explanation, "setup's \(page) page has no description")
        if let last {
            XCTAssertTrue(appears(last), "setup's \(page) page has no last row")
        }
        settle(window)
        saveWindow(window, "setup-\(page)")
        let end = last?.frame.maxY ?? explanation?.maxY ?? 0
        for button in page.next == nil ? ["Share with Kayden", "Don’t Share"] : ["Continue"] {
            let place = window.buttons[button].frame
            log("setup \(page): the page ends at \(end), \(button) at \(NSStringFromRect(place)), scroll bars \(window.scrollBars.count)")
            XCTAssertTrue(window.frame.contains(place), "\(button) is out of sight on setup's \(page) page")
            XCTAssertLessThan(end, place.minY, "setup's \(page) page doesn't fit over the buttons")
        }
        XCTAssertEqual(window.buttons["Back"].exists, page.previous != nil, "Back on setup's \(page) page")
    }

    /// Clicks one of the two answers on setup's last page, which closes setup.
    private func answer(_ button: String, in window: XCUIElement) {
        window.buttons[button].click()
        let end = Date().addingTimeInterval(5)
        while window.exists && Date() < end {
            usleep(100_000)
        }
        XCTAssertFalse(window.exists, "\(button) didn't close setup")
    }

    /// Whether Share App Analytics in the General pane is as setup's answer left it,
    /// with a picture of the pane. It's the pane's last checkbox, and looked for there
    /// because its name has the lines under it too.
    private func checkSharing(_ settings: XCUIElement, _ shares: Bool) {
        func follows() -> Bool { settings.checkBoxes.allElementsBoundByIndex.last.map(isOn) == shares }
        let end = Date().addingTimeInterval(5)
        while !follows() && Date() < end {
            usleep(100_000)
        }
        XCTAssertTrue(follows(), "Share App Analytics isn't \(shares ? "on" : "off") after setup")
        saveWindow(settings, shares ? "settings-general-sharing" : "settings-general-not-sharing")
    }

    /// The first run's setup window, with Tailscale's Funnel off, as on a Mac
    /// that has Tailscale but hasn't set up Funnel yet, answered with a no at the end.
    /// Then Set Up Again…, which opens setup on its first page and shows Open at login
    /// as it is, answered with a yes. The General pane's switch follows both answers.
    func testSetup() {
        log("setup: demo phase \(Self.demoPhase)")
        let app = launch(setupShown: false, tailscale: 2)
        defer { app.terminate() }
        let window = app.windows["Set Up Issun"]
        guard appears(window) else {
            saveText(app.debugDescription, "setup-missing-tree")
            XCTFail("no setup window")
            return
        }
        // The app isn't the active one until a click, and its default button is gray
        // till then. The middle of the first page has nothing to press.
        window.coordinate(withNormalizedOffset: CGVector(dx: 0.5, dy: 0.5)).click()
        checkSetupPage(window, .tailscale, last: window.buttons["Check Again"])
        window.buttons["Continue"].click()
        checkSetupPage(window, .relay, last: window.staticTexts["Port"])
        typeLongAddress(in: window, "setup-relay-long")
        XCTAssertEqual(window.scrollBars.count, 0, "setup's relay page scrolls with a longer address")
        window.buttons["Continue"].click()
        let login = window.switches.firstMatch
        checkSetupPage(window, .login, last: login)
        XCTAssertTrue(isOn(login), "Open at login doesn't start on in the first setup")

        window.buttons["Back"].click()
        XCTAssertNotNil(frame(ofText: SetupPage.relay.title, in: window), "Back didn't show the page before")
        XCTAssertEqual(window.textFields.firstMatch.value as? String, Self.longAddress, "Back lost the address typed on the page before")
        window.buttons["Continue"].click()
        XCTAssertTrue(appears(login), "Continue didn't show the page after")
        window.buttons["Continue"].click()
        checkSetupPage(window, .analytics)
        // Neither answer is the default button, so Return isn't one of them.
        window.typeKey(.return, modifierFlags: [])
        usleep(500_000)
        XCTAssertTrue(window.buttons["Don’t Share"].exists, "Return answered setup's last page")

        // Setup closes, and Issun goes on running in the menu bar.
        answer("Don’t Share", in: window)
        XCTAssertNotEqual(app.state, .notRunning, "Issun quit when setup closed")

        guard let opened = openMenu(app, "setup-done-menu"),
              let settings = openSettings(from: opened.menu, of: app),
              choosePane(settings, "General")
        else { return }
        let checkbox = settings.checkBoxes["Open at login"]
        XCTAssertTrue(isOn(checkbox), "Continue didn't turn open at login on")
        checkSharing(settings, false)

        // Only the setup that opens by itself turns it on by itself.
        checkbox.click()
        settings.buttons["Set Up Again…"].click()
        XCTAssertNotNil(frame(ofText: SetupPage.tailscale.title, in: window), "Set Up Again… didn't open setup on its first page")
        window.buttons["Continue"].click()
        window.buttons["Continue"].click()
        XCTAssertTrue(appears(login) && !isOn(login), "Set Up Again… turns open at login on by itself")
        window.buttons["Continue"].click()
        XCTAssertNotNil(frame(ofText: SetupPage.analytics.title, in: window), "Continue didn't show setup's last page again")
        answer("Share with Kayden", in: window)
        checkSharing(settings, true)
    }

    /// The menu's first line with nothing playing: before anything has pushed to
    /// Issun, while the source is quiet, and while it's paused.
    func testNothingPlaying() {
        let lines = [
            (phase: 7, name: "first-push", line: "Waiting for the First Push"),
            (phase: 5, name: "quiet", line: "Source Quiet Since "),
            (phase: 2, name: "paused", line: "Not Playing"),
        ]
        for (phase, name, line) in lines {
            let app = launch(setupShown: true, tailscale: 3, phase: phase)
            defer { app.terminate() }
            guard let titles = openMenu(app, "menu-" + name)?.titles else { return }
            XCTAssertTrue(titles.first?.hasPrefix(line) ?? false, "the menu doesn't start with \"\(line)\": \(titles)")
        }
    }

    /// With Funnel off, nothing outside setup says so: the menu has no line for it, and
    /// the General pane has no row with Turn On Funnel and Check Again.
    func testTailscaleOnlyInSetup() {
        let app = launch(setupShown: true, tailscale: 2)
        defer { app.terminate() }
        guard let opened = openMenu(app, "menu-funnel-off") else { return }
        XCTAssertFalse(opened.titles.contains { $0.contains("Tailscale") || $0.contains("Funnel") },
                       "the menu has a line about Tailscale: \(opened.titles)")

        guard let window = openSettings(from: opened.menu, of: app) else { return }
        if choosePane(window, "General") {
            for button in ["Turn On Funnel", "Check Again"] {
                XCTAssertFalse(window.buttons[button].exists, "General has \(button)")
            }
            saveWindow(window, "settings-general-funnel-off")
        }
        window.typeKey("w", modifierFlags: .command)
    }

    /// The listing's pictures, of the whole screen as the Mac App Store's are:
    /// setup's relay page with its QR code showing, then the menu open over the
    /// Source pane. The workflow sets the desktop picture and a 16:10 screen first.
    func testListing() {
        let screen = NSScreen.main
        log("listing: screen \(NSStringFromRect(screen?.frame ?? .zero)), scale \(screen?.backingScaleFactor ?? 0)")
        let first = launch(setupShown: false, tailscale: 3)
        let setup = first.windows["Set Up Issun"]
        if appears(setup) {
            setup.buttons["Continue"].click()
        }
        // The QR code's Show is the page's first, above the key's.
        let showCode = setup.buttons["Show"].firstMatch
        if appears(showCode) {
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

    /// The list under Status with one source, four and two, in the settings window and
    /// in setup: its words, whether it starts open, and its triangle. Two come last,
    /// because Issun keeps what the triangle's clicks choose. build.yml forgets it
    /// between the dark run and the light one.
    func testSources() {
        for (count, words, startsOpen) in [(1, "Connected", true), (4, "Connected to 4 Devices", false), (2, "Connected to 2 Devices", true)] {
            let app = launch(setupShown: true, tailscale: 3, sources: count)
            defer { app.terminate() }
            guard let opened = openMenu(app, "sources-\(count)-menu"),
                  let window = openSettings(from: opened.menu, of: app), choosePane(window, "Source")
            else { return }
            // The triangle's element has the words beside it too.
            let triangle = window.disclosureTriangles.firstMatch
            guard triangle.waitForExistence(timeout: 10) else { return XCTFail("the list of \(count) has no triangle") }
            XCTAssertEqual(triangle.label, words, "Status says something else")
            XCTAssertEqual(window.staticTexts["Ammy on iPhone"].exists, startsOpen, "the list of \(count) starts \(startsOpen ? "closed" : "open")")
            saveWindow(window, "sources-\(count)")
            saveText(window.debugDescription, "sources-\(count)-tree")
            if count == 2 {
                // A click on the words does nothing, as everywhere on a Mac. The triangle
                // starts where the names do.
                let inset = window.staticTexts["Ammy on iPhone"].frame.minX - triangle.frame.minX + 4
                let middle = triangle.coordinate(withNormalizedOffset: CGVector(dx: 0, dy: 0.5)).withOffset(CGVector(dx: inset, dy: 0))
                middle.click()
                settle(window)
                XCTAssertFalse(window.staticTexts["Ammy on iPhone"].exists, "the triangle left the list open")
                saveWindow(window, "sources-2-closed")
                middle.click()
                settle(window)
                XCTAssertTrue(window.staticTexts["Ammy on iPhone"].exists, "the triangle left the list closed")
            }
            window.typeKey("w", modifierFlags: .command)
        }
        let first = launch(setupShown: false, tailscale: 3, sources: 2)
        defer { first.terminate() }
        let setup = first.windows["Set Up Issun"]
        guard appears(setup) else { return XCTFail("no setup window") }
        setup.buttons["Continue"].click()
        XCTAssertNotNil(frame(ofText: "Ammy on iPad", in: setup), "setup doesn't list the sources")
        XCTAssertEqual(setup.disclosureTriangles.firstMatch.label, "Status, Connected to 2 Devices", "setup's triangle has another name")
        settle(setup)
        saveWindow(setup, "sources-2-setup")
    }

    /// The Source pane's heading, over the rows at the pane's leading edge, and its
    /// address, which shows whole, on more lines when it's longer than the field.
    private func checkSource(_ window: XCUIElement) {
        guard let heading = frame(ofText: SetupPage.relay.title, in: window),
              let status = frame(ofText: "Status:", in: window),
              let endpoint = frame(ofText: "Endpoint:", in: window)
        else {
            XCTFail("Source has no heading over its rows")
            return
        }
        XCTAssertLessThan(heading.maxY, status.minY, "Source's heading isn't over its rows")
        // Endpoint: is the widest label, so it starts where the pane's content does.
        XCTAssertEqual(heading.minX, endpoint.minX, accuracy: 2, "Source's heading isn't at the pane's leading edge")

        let field = window.textFields.firstMatch
        let address = field.value as? String ?? ""
        let width = (address as NSString).size(withAttributes: [.font: NSFont.systemFont(ofSize: NSFont.systemFontSize)]).width
        log("source: heading \(NSStringFromRect(heading)), field \(NSStringFromRect(field.frame)), address \(width) wide")
        XCTAssertGreaterThan(field.frame.width, width, "Source's field cuts off \(address)")
        typeLongAddress(in: window, "settings-source-long")
    }

    /// Types the long address over the one in the endpoint's field, saves a picture, and
    /// checks that the field takes another line for it. Issun doesn't save what's typed.
    private func typeLongAddress(in window: XCUIElement, _ name: String) {
        let field = window.textFields.firstMatch
        let before = field.frame
        field.click()
        field.typeKey("a", modifierFlags: .command)
        field.typeText(Self.longAddress)
        settle(window)
        log("\(name): field \(NSStringFromRect(before)) before, \(NSStringFromRect(field.frame)) with a longer address")
        saveWindow(window, name)
        XCTAssertGreaterThan(field.frame.height, before.height, "the field in \(name) doesn't wrap a longer address")
    }

    /// The menu, then each pane of the settings window, then About Issun.
    func testMenuAndSettings() {
        let screen = NSScreen.main
        log("start: out \(out.path), screen \(NSStringFromRect(screen?.frame ?? .zero)), scale \(screen?.backingScaleFactor ?? 0), demo phase \(Self.demoPhase)")
        let app = launch(setupShown: true, tailscale: 3)
        defer { app.terminate() }
        guard let opened = openMenu(app, "menu") else { return }
        let titles = opened.titles
        saveText(app.debugDescription, "menu-tree")
        // Phase 6 plays a song, "title · artist" in the menu.
        XCTAssertTrue(titles.contains { $0.contains(" · ") },
                      "the menu has no song from the receiver: \(titles)")
        // Nothing is wrong, so no problem shows.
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
            checkSource(window)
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
