# Linux lab

This branch holds a lab, not Issun. Its workflow, `.github/workflows/linux-lab.yml`, starts GNOME and KDE Plasma without a display in Arch Linux containers on GitHub's runners. It opens each desktop's own screens for a service that runs in the background and records each one in light and dark, with the screen's accessibility tree. The pictures are references for Issun's Linux version, and the design library keeps them with the versions they show.

`lab/run.sh` sets up the container and runs `lab/gnome-session.sh` or `lab/kde-session.sh` once for each appearance, each in a D-Bus session of its own. `lab/atspi.py` reads and drives the apps through AT-SPI, the Linux accessibility bus. `lab/background-monitor.py` stands in for the portal's list of apps that run in the background, so GNOME Shell shows its Background Apps list with Pika Backup in it.

Each desktop runs in a container the workflow starts with `docker run`, so KDE's can get the runner's `/dev/udmabuf`. The runner has no GPU, and KWin 6.8.4 renders with Mesa's software device only through that file.

The branch has its own history, apart from `main`'s, and nothing here is built into a release.

## Runs

| Run | Commit | What happened |
|---|---|---|
| 50239132660 | 8ec8f9d | Both desktops failed to start: logind, KWin's file capabilities and the missing machine ID. |
| 50241634651 | 069a549 | GNOME Shell waited two minutes, because `gdbus` read the check's `"ready"` as a GVariant. KWin quit with "Found no render device!". |
| 50244323646 | 925c3ca | Both desktops ran, and KWin drew through `/dev/udmabuf`. Every action's name was lost to a missing call, so clicks fell back to the pointer, and each session's first click did nothing. |
| 50245320088 | 1ca3f78 | Both desktops ran, and AT-SPI actions pressed GNOME Settings' Remote Login tab and Kasts' Settings. Kirigami Gallery's cards offer only Set Focus, so its pages stayed closed. |

The design library's `linux/` folders keep the pictures of the last two runs, with each picture's run, and `linux/gnome-and-kde/NOTES.md` there has what the lab found. The pictures aren't in this repository.
