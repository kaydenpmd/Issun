# Issun for Mac, a mockup

This branch holds a mockup of Issun on the Mac, not Issun itself. It is a SwiftUI app with made-up data, laid out the way Mac apps lay out the same things: a menu bar extra whose menu shows what's playing and the status, and a settings window with General, Source and Diagnostics panes in its toolbar. Its UI tests open both on GitHub's macOS 27 runner and save pictures of them in dark and light, beside the settings windows of Terminal and Calendar as references (`.github/workflows/mac-mockup.yml`).

`lab/run-mode.sh` and `lab/UITests/LabTestCase.swift` are copies of the design library's template `macos-ui-test-lab`, kept as the template has them.

The branch has its own history, apart from `main`'s, and nothing here is built into a release.

`results/` has the pictures of run 49792049883 of Dec 16, 2026, on macOS 27.0.1 (26A434), in dark and light: the menu's screen and the three settings panes, with each appearance's test log. They are kept here because the run's download expires on Dec 19, 2026.

The settings panes General and Diagnostics have separators between their groups, as Calendar's settings window draws them, since the owner said yes to them on Dec 16, 2026. The owner asked that day to leave two questions for later, whether Issun on the Mac lives in the menu bar alone, as here, or in the Dock too, and the settings window's width of 500 points and its panes' icons. Later that day the owner settled both as this layout has them: "i'll just go with the layout you made since i don't really know macos app etiquette".
