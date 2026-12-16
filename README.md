# Issun for Mac, the mockup's first layout

This branch keeps the first layout of a mockup of Issun on the Mac, to compare with the layout on `mac-mockup-lab`. It is a SwiftUI app with demo data: a menu bar extra where Windows has the tray icon, and a settings window with the Windows window's sections in one long form. Its UI tests open both on GitHub's macOS 27 runner and save pictures of them in dark and light (`.github/workflows/mac-mockup.yml`).

The branch has its own history, apart from `main`'s, and nothing here is built into a release.

`results/` has the pictures of run 49786835682 of Dec 16, 2026, on macOS 27.0.1 (26A434), in dark and light: the menu's screen, the settings window at three places in its scroll, and the window with Diagnostics and Log open. `events.txt` is the test's log for both appearances. They are kept here because the run's download expires on Dec 19, 2026.
