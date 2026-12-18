# Context for Claude Code

**This file is the current state and the rules. `HISTORY.md` has the story of how they came about**: every measurement, test, install, correction and rejected approach, and this file as it was up to Nov 15, 2026, under the section names used here. Read the matching section there before redoing anything this file calls settled, and before reopening a decision.

**Keeping it that way.** When something changes, edit this file to say what is true now, in as few lines as it takes. Write the story at the end of `HISTORY.md` under a dated heading: what was tried, measured, seen or rejected, with dates and evidence. Rules and current facts go here, and the narrative goes there. Each install of a new build is a line in `HISTORY.md`, not here. Code comments that cite "CLAUDE.md" and a section name mean `HISTORY.md` when the section is only a pointer here.

**Check `git log`, `gh release list -R kaydenpmd/Issun` and `/version`, not this file, for what has been released and what is installed.**

## What it is

**Issun** receives now-playing JSON on `127.0.0.1:8787` behind Tailscale Funnel and sets Discord Rich Presence through the Discord desktop app's local IPC pipe, a socket file on the Mac. Its first source is **Ammy** (iOS, `C:\Users\links\Repos\Ammy`), which reads Apple Music. It replaced relay.py on Sept 22, 2026, and keeps every behavior relay.py had, including the fixes that cost days to find. The name is from Ōkami, where Issun does the talking Amaterasu, "Ammy", can't.

```
iPhone (Ammy) ──https──▶ <machine>.<tailnet>.ts.net (Tailscale Funnel) ──▶ Issun, 127.0.0.1:8787 ──named pipe──▶ Discord desktop
```

**There is no rollback** (the owner, Sept 25, 2026: "kill relay.py it's obsolete"). The last relay.py is `git -C C:\Users\links\Repos\Ammy show 3b7875c:bridge/relay.py`. Tailscale Funnel is the only way in, and Issun's address is always Tailscale's. The Public address override was removed on Nov 13, 2026, and a `publicBase` in settings.json is ignored. The `cloudflared` service is still the owner's to remove (Ammy's CLAUDE.md).

**Why it's built this way.** Discord has no Rich Presence SDK on iOS, and setting presence from a phone means a user-token Gateway connection, which is self-botting and against ToS. The phone never talks to Discord. **Any change that moves Discord communication onto the phone is wrong.** Presence needs the PC awake with Discord desktop open, and that cost is accepted.

## Where things stand

`main` is released through 2026.12.18-dev (225edb8, Dec 18, 2026), the first release on .NET 10, which has been installed on the owner's PC since 02:39 that day, in place of 2026.12.17.2-dev (7930853), kept as `Issun.exe.7930853.bak`. 2026.12.17-dev was the first release with a date for its version and the first with the Mac app. Build 222 has the recheck's changes the owner said yes to, the code comments by the writing rules, and the log written from a thread of its own. Build 224 makes the "Couldn't start" card's words selectable, and build 225 takes the page title out and makes the section headers and setup's titles headings for Narrator (HISTORY.md, Dec 12, 2026). Build 227 shows what's wrong as InfoBars in place of the Status section. Its Connect your relay starts with the Status card and has a Port card under Key, and Settings has no Port field, because new settings choose a free port (HISTORY.md, Dec 16, 2026). The text in the window is the owner's from the wording page (claude.ai/artifact/BKtxXmKxc3ot9CSi7D2xRJ), with build 219's words where the placeholders were and build 222's changes. "New key" is the owner's word.

Issun for the Mac (The Mac app, below) has been on `main` since 894f553. Every release has a Mac download but 2026.12.17.1-dev, whose Mac job failed the half-close test (HISTORY.md, Dec 17, 2026, "Why the half-close test failed"). Since Dec 17, 2026, the Mac job runs Issun.Core's tests up to 4 times before a release goes without the Mac app, and Issun's page on apps.kaydenpmd.net then keeps offering the last Mac app it had, as the owner asked that day: "show the last one, but also ideally keep trying until it works please" (HISTORY.md, Dec 17, 2026, "The Mac job tries the tests again"). Nobody has opened it on a Mac, because the owner has none ("nope", Dec 17, 2026).

Tailscale Funnel passed nothing from Dec 4, 2026, until Dec 11, 2026, at 15:57, because Cloudflare WARP dropped Tailscale's full-size packets. WARP stays off (Ammy's CLAUDE.md, "The receiver on the PC"). Ammy build 296 checked in with build 219 at 15:58:40 that day.

**Not yet seen on the owner's PC or in a real window:**
- setup opening on the Tailscale page on the owner's PC (the sandbox's first run has); the sandbox's `qrrules` and `tailscale` steps, not run since setup lost its Discord page on Nov 16, 2026
- build 219's words on the owner's PC. Windows Sandbox showed Connect your relay, the Tailscale page's address error and the endpoint error in real windows on Dec 11, 2026. The install errors, the new-key and QR code errors and the Discord InfoBar's 4000 message have shown nowhere yet.
- build 222's times in Windows' formats and its selectable error lines, in any real window.
- build 227's InfoBars on the owner's PC. On Dec 16, 2026, Windows Sandbox showed the Discord, Tailscale and receiver InfoBars in a real window, the receiver's while another program had its port, and UI Automation could select each message. The "Couldn't start" InfoBar has shown nowhere yet, and Narrator has read none.
- build 225's window without the page title on the owner's PC, and Narrator moving between its headings. Windows Sandbox showed the window and read both heading levels through UI Automation on Dec 12, 2026. Windows Sandbox checked its tooltip's first line, the QR code's name for screen readers and Copy's clipboard options on Dec 12, 2026.
- the setup pages' slide; the QR blur animating on real hardware
- the centered column in a maximized window; a real non-square cover; the one-line title; covers at 150% (`--screenshot` above 1x can't judge them)
- the update over an old build 48, and scanning the white-on-black QR code with Ammy
- explicitness by lookup. Apple's public Lookup returned only clean editions on Nov 13, 2026, so `trackExplicitness` may never say explicit
- the live test's skip, pause and days of `uptime.log` (Queued work, "The live test")
- build 175's look (setup's status rows with no dots, and its not-installed card, "Tailscale isn't installed" with Install) outside `--screenshot` renders
- the review fixes of Nov 27, 2026 (HISTORY.md): Narrator reading out status lines, Connected's check with a Contrast theme on, the tray icon after a scale change, a canceled shutdown, and the stop at reboot now at WM_ENDSESSION
- the Mac app outside CI. Only CI's Mac runners have opened it, under the UI tests.
- the look fixes of Nov 28, 2026 (HISTORY.md) on the owner's PC. Windows Sandbox showed them in real windows at 150%, with Mica, but not in light mode, at 100%, with Narrator or a Contrast theme, or with a long error in a real window.

## What Issun is, in anything a user reads

**A Discord receiver for any source, never "Ammy's receiver".** The owner, Sept 23, 2026: "remove all references to ammy STOP. but don't remove references to discord. this is meant for discord." The window, tray and notices say **source**, not Ammy or phone. The rule goes one way. Issun names Discord and Ammy never does, and **Issun's framing must stay out of Ammy's** listing, landing page, permission strings and UI.

- The README says what Issun is, what it needs and how to install it, and doesn't name a source. The Start menu entry and the Apps entry have no description or Publisher. The .exe's version resource names a company, kaydenpmd, because the .NET SDK copies `Authors` in `Directory.Build.props` into Company when none is set, and Windows' Startup apps page shows it as Issun's publisher. The owner keeps it (Nov 28, 2026: "Keep kaydenpmd"). Since Dec 5, 2026, public text and interface text are Claude's to write by the global CLAUDE.md's rules, and new text goes out without the owner checking the wording.
- Ammy's name stays on purpose in the `X-Ammy-Relay` header (Ammy checks for it), in log lines kept word for word from relay.py (`[init] phone reports Ammy …`), and in this file and code comments.
- **Locked by the owner (Sept 23, 2026)**, enforced in `IssunHost.Locked()` on load and Apply: the member list shows the artist (status display type 1), the card never gets an album line, and cover matching uses the 0.35 floor. The `Settings` fields stay for the parity tests. Don't put them back in the window without asking.
- No progress bar in the window (removed Sept 24, 2026). Discord's card keeps its own. Don't bring it back without asking.
- **The Now playing card is Windows' Quick Settings media card** without its app-name row and buttons: title (Body Strong) over artist (Caption), one line each with "…" and the full text on hover, cover on the right at 58 epx, text centered against it, 24 of padding (design library, `microsoft\windows11-media-controls`). "i just want title and artist", so no source line and no Discord line. With nothing playing, "Not playing" is the card's only text. With no cover, the square is empty, in `ControlAltFillColorQuarternary`, without a note or a hairline.
- **The main window is laid out as a Windows Settings page** (the look audit of Nov 27, 2026, design library `audits/issun-2026-11-27`, fixed Nov 28, 2026). It has no page title, because its one page would repeat the title bar's Issun. The page starts at Now playing, 13 epx under the title bar, with an InfoBar above it for each thing that's wrong (below). Each section header starts 32 epx under the card above. Settings that wait for Apply are check boxes at a card's left, with the setting's name as the label. Diagnostics and Log have header icons (E9D9, E81C), so what they open lines up under the title. The version is in an About section at the end, as Microsoft's Guidelines for app settings recommend. An error is an `ErrorLine`, InfoBar's error glyph pair beside Body text in the primary color.
- **What's wrong shows as an InfoBar at the top of the main window, only while it's wrong**, and there's no Status section, since Dec 16, 2026 (the owner: "i only want these things to show up as a banner if there's an error. like how ammy tells you if it doesn't have music access"). Discord, the receiver and Tailscale each have one, and so does "Couldn't start". Their words are the ones the status rows had (`StatusText.DiscordProblem`, `ReceiverProblem` and `TailscaleProblem`). Tailscale's is a Warning while Funnel reaches Issun with a caveat and an Error otherwise, with Turn on Funnel and Check again under its message. Discord's keeps its words while Discord reconnects, so it doesn't close and open again with each try. None can be closed, because each goes when its problem does. Their messages can be selected (`Views/ProblemInfoBar`).
- Covers are decoded to exactly the pixels drawn, at the window's current scale, redone when it changes (`MainViewModel.CoverScale`), shrunk with WIC's Fant as Quick Settings does. **A non-square cover is fitted, never cropped** ("i will not publish something that crops album art"). Covers get a one-physical-pixel hairline in `ControlStrokeColorDefault`.
- **Never assume the display's scale.** Anything sized in pixels reads the window's current scale (`XamlRoot.Changed`), and a log line's dpi says which display it was.
- **The explicit badge** is a drawn `Path`, built from SF Pro's 🅴 proportions at the title's cap height (the owner chose "Draw Apple's design", and the numbers are in `MainView.xaml`), and its screen-reader name is "Explicit". `TrackText.Explicit` takes the push's JSON `true`/`false` first (`false` overrides the catalog), else the store-ID lookup's `trackExplicitness`, never fuzzy search. Discord has no field for it, so only the window and `GET /now-playing` show it.

## Interface text

Microsoft's rules in the design library's rulebook (`cross-platform/interface-text/NOTES.md`) apply to the Windows app. The Mac app follows Apple's. There the owner's Windows text takes Apple's form, such as "Set Up Again…" and "New Key". Since Dec 5, 2026, new strings go out without the owner checking the wording, and a change to a string already in the window waits for the owner's yes (global CLAUDE.md). Choices made here, with the reasons in HISTORY.md (Nov 28 and Dec 11, 2026):

- The main window has no page title, the owner's choice of Dec 12, 2026. Windows' own pages don't repeat the title bar's words (design library, `audits/issun-2026-11-27/NOTES.md`, "Mistakes found", Dec 12, 2026).
- The tray is the "system tray", Windows 11's own word in Settings ("Show time and date in the System tray"), where Issun said "notification area".
- Times use the formats set in Windows, the short time on the same day and the month and day before it on another, such as "September 20, 9:14 PM" (`TimeText.Moment`).
- The card that reports whether a source has checked in is titled Status, first in Connect your relay, the owner's word and place of Dec 16, 2026 ("move the "source" card to the top of the section, and rename said card to "status."").
- The version is under an About header, the section Microsoft's Guidelines for app settings name.
- An error that includes the system's own message reads "Couldn't <do it>: <message>", the form the window's other errors have.
- A line that shows work in progress is a verb phrase ending in the ellipsis character, as "Checking…", "Connecting…", "Working…" and "Installing Tailscale…" are, and as Windows shows "Loading your personal settings ..." (`AZ:load`).
- A message that sends people to a button says "select", and joins the steps with ", and then", as Microsoft's own examples do.
- The pairing card's field is Endpoint, and its messages say "endpoint" too.

The owner OK'd Issun, Source and About, and the version shown without "Issun" in front, on Nov 28, 2026 ("OK all four"). Source became Status on Dec 16, 2026.

## The Discord application and "Listening to"

- **One application ID, built in** (`DiscordApplication.Id` in `src/Issun.Core/Discord/DiscordApplication.cs`, the owner's own, named Issun). No field anywhere changes it ("just have it in wherever it's supposed to be in the code"), and an old `discordClientId` in settings.json is ignored and dropped. The ID isn't secret.
- **What follows "Listening to" comes from the source.** A push's `activity_name` (trimmed, clipped to 128) goes out as the activity's `name`. Ammy sends "Apple Music". With none, Discord shows the application's name. No UI sets it. If Discord refuses an activity, the fallback drops `name` with the other optional fields.
- **Discord caches the application's name.** After a rename, check `discord.com/api/v10/applications/<id>/rpc`, then restart Discord, before suspecting Issun.
- The application's icon is the 1024 px blurple square from `tools/make_icon.py <out> --square`. The black-and-white one is the old icon.
- A handshake close 4000 means Discord no longer has the application this build names. The Discord InfoBar then says "Discord doesn't recognize this version of Issun. Install the latest version." (`PresenceWorker.InvalidIdDetail`).

## The icon

Two waves arriving at a speech bubble, the other half of Ammy's icon, drawn as Discord draws its own on Windows since Nov 14, 2026 ("issun is more of a discord-adjacent tool"). `tools/make_icon.py` makes `Assets\issun.ico` (a flat blurple disc, #5662F6, the picture white, no gradient or shadow), `Assets\tray.ico` (the white picture alone with Discord's soft halo, embedded in the .exe as the managed resource `Issun.tray.ico`) and, with `--square`, the Discord application's icon. Measurements in the design library, `discord/windows-icons/`. **After an icon change, the shell must be told**, or the taskbar keeps the cached picture. `ShellIcons.Refresh` does it after an install or a new build at the installed path.

## Layout

```
Issun.sln
Directory.Build.props           The dev label (<VersionSuffix>); CI sets the date
global.json                     The .NET SDK: 10.0.405 or a newer .NET 10 SDK
.github/workflows/build.yml     test, publish the .exe and the Mac app, release, on every push to main
.github/version.sh              the version's prefix, the version, the SHA and the tag, for both jobs of build.yml; Nuzzle's Windows build has a copy
.github/day-number.sh           the number of a day's later releases, from the release tags; Ammy, Albums and Nuzzle have copies
.github/select-xcode.sh         the runner's newest Xcode release; Ammy, Albums and Nuzzle have copies
src/Issun.Core/                 everything that isn't UI, testable without a window
  Contracts.cs                  the seams between modules; read this first
  Push.cs                       NowPlayingPush, TrackInfo, TrackText (defaults, 128-char clip, track key)
  Settings.cs                   Settings, IConfig / MutableConfig, ISettingsStore
  Timing.cs                     relay.py's timing constants
  Log.cs                        "[tag] message" lines: file, in-memory ring, per-test capture
  LogFileWriter.cs              the log file's own thread: queue, append, move to .old
  Clock.cs                      IClock, SystemClock, ManualClock, unix-seconds helpers
  Paths.cs                      where state lives; ISSUN_HOME
  IssunInfo.cs                  Version, Commit, IsRelease, VersionAndCommit, Wire
  <Module>/                     one folder per module, namespace Issun.Core.<Folder>
src/Issun/                      WinUI 3 window and tray; talks only to IIssunHost
src/Issun.Receiver/             the Mac app's receiver, a program of its own (Native AOT)
src/Issun.Mac/                  the Mac app: SwiftUI, XcodeGen's project.yml, UITests
tests/Issun.Core.Tests/         xUnit, one folder per module, namespace Issun.Core.Tests.<Folder>
tools/                          make_icon.py, install-local.ps1, version-prefix.ps1, sandbox/
README.md                       What Issun is, what it needs and how to install it
HISTORY.md                      How everything got this way
```

| Module | Types | Was, in relay.py |
|---|---|---|
| state (`State/`) | `PhoneState`, `PhoneDiagnostics`, `UptimeLog`, `CheckinProcessor` | `State`, `record_phone_version/diag`, `_diag_summary`, `_log_line`, `note_checkin`, `note_silence`, `_gap_verdict`, `print_summary`, the middle of `do_POST` |
| activity | `ActivityBuilder`, `Playhead`, `DiscordText` | `build_payload` minus artwork, `Playhead`, `pad_for_discord`, `_materially_different` |
| artwork | `ArtworkResolver` | the store-ID lookup, `_album_url`, uploaded JPEGs, cache pruning, `_normalize` / `_similarity` / `_score` (an exact port of `difflib.SequenceMatcher`), fuzzy search |
| discord | `DiscordIpcClient`, `PresenceWorker` | pypresence itself, `rpc_worker`, `push_with_fallback` |
| server | `RelayServer` (Kestrel) | `Handler`, `QuietHTTPServer`, `public_state` |
| platform | `SettingsStore`, `KeyGenerator`, `Autostart`, `TailscaleCli`, `SelfInstall`, `StartMenuShortcut` | `.env`, `install-task.ps1`, the hand-typed `tailscale funnel` command |
| host | `IssunHost` | `main()`: builds every module, wires them, gives the window one object |
| ui | `App`, `MainWindow`, `SetupWindow`, the tray, `DemoHost`, `HostFactory` | a PowerShell window and `relay.log` |

## Rules every module follows

- **Thread-safe.** Kestrel's threads, the presence worker's loop and the UI thread all touch state.
- **Invariant culture** for anything parsed, logged or put on the wire.
- **Log lines are data, and keep their wording.** relay.py's lines keep its exact text, em dashes included, and the lines Issun added keep theirs. The owner reads them and searches months of logs, and `Summarize()` and Ammy's `local/reboot_census.ps1` parse some of them. Don't tidy the wording. A new log line follows the writing rules (global CLAUDE.md), unless it joins a family of lines that something parses, and then it takes that family's form. Settled at the recheck of Dec 11, 2026 (HISTORY.md).
- **Every failure path logs.** Silent failure is this project's recurring bug.
- **Time is injected**: `IClock` returns unix seconds as a double. Tests use `ManualClock`.
- **Parity is checked against Python and frozen into C#** as literals. To generate more, work in a scratch folder, since importing relay.py creates `./art_cache`. Both `generate_parity.py` scripts extract relay.py from commit `3b7875c`. Stub `artwork_by_store_id`, `store_uploaded_artwork`, `existing_uploaded_artwork`, `artwork_url` and `catalog_links` so nothing touches the network. pypresence 4.6.2 is installed for Python 3.14.
- **`Contracts.cs` is shared by every module.** Change it deliberately and update every implementation in the same commit.

## Build, test, run

```
dotnet build Issun.sln
dotnet test
dotnet run --project src/Issun -- --demo
```

.NET 10 SDK, 10.0.405 or newer, which `global.json` asks for. Windows only, x64 only (`win-x64`). `dotnet build Issun.sln` puts the app in `src/Issun/bin/Debug/net10.0-windows10.0.22621.0/win-x64/` (the solution builds it as Any CPU). A build of the project itself, as `dotnet run --project` does, goes to `bin/x64/Debug/...` instead. **Render from the folder you just built**, because the other one has an older build.

- `--background`: start in the tray (the autostart entry passes it).
- `--demo`: `DemoHost`, a fake that never writes into the real data folder. It plays real songs: the ones the owner offered for the pictures on Dec 16, 2026, and "i" by Kendrick Lamar for its one-character title. Windows' pictures show "Some Years", from `--demo-phase 0`, and the Mac's show "Ubiquitous", from `--demo-phase 6`. The covers come from a song list (`songs.json` and `covers\`) named by `ISSUN_DEMO_SONGS`, which `tools\demo_songs.py` fetches from Apple's catalog for the sandbox, because this repository doesn't keep covers. The Mac's tests run without a list, because the Mac app shows only a song's title and artist. Without a list the songs show the placeholder. On the owner's PC the list is `%LOCALAPPDATA%\Issun demo songs\`, the owner's listening, which stays off this public repository. It has held 227 songs since Nov 16, 2026. Each run picks three of them at random for three of the demo's places, and `scripts\expand.py` there adds more from the logs.
- `--screenshot <png>` (with `--demo`): renders the window offscreen and exits.
  **A session looks at the UI by rendering it and reading the PNG.** Never put a window on the owner's desktop. `--setup-page 0..2`, `--expanded` (the QR code), `--demo-tailscale 0..3`, `--press-next`, `--theme dark`. Each PNG gets a `.text.json` of every visible text and its position, for wording pages. It refuses from a disconnected Remote Desktop session, so use the sandbox's `shots` step then. States that need a click (installing, Funnel failing, Next refused) take `local/screenshot-press/` (private and never committed, and its NOTES.md says how), applied in a scratch copy only.
- `--uninstall`: what Settings › Apps runs. Removes the Run entry, Start menu entry, Apps entry and install folder. Settings, key, logs and history stay. Asks nothing, since Windows asks first.
- `ISSUN_HOME`: puts the config and data folders under one directory.
- No `--version` or `--summary`, since a WinExe has no console. Use `GET /version`, the .exe's properties, or the window's Diagnostics section.
- A single-file .exe unpacks about 180 MB into `%TEMP%\.net\Issun\<hash>`, and `StaleUnpacks` deletes earlier builds' folders on start.

**Testing on a clean PC: Windows Sandbox.** `pwsh tools/sandbox/run.ps1` (from PowerShell, not the Bash tool) builds a release-numbered .exe and runs `tools/sandbox/test.ps1` inside the sandbox: first run, setup page by page, the self-install's entries, a second launch, the tray, an update over a running copy, uninstall. Every check prints `ok` or `FAIL`, and the output goes to `%LOCALAPPDATA%\IssunSandbox\<time>\out`. `-Keep`, `-Steps first,update`. `address` and `qrrules` each need a fresh sandbox, `shots` renders every screen, `listing` takes the site's Windows picture (The site's pictures), and `port` follows `first` (`-Steps first,port`) to take port 8787 inside the sandbox and check what the window says. About two minutes. **The sandbox is the only place a self-installing build may run on this PC.** Computer use can't see it, so the test drives itself with UI Automation. It can't test Discord, Tailscale or the phone.

### Testing without touching the live setup

The owner's receiver is live on this machine. Hard limits:

- **Never bind port 8787.** Tests pick free ports.
- **Never connect to `\\.\pipe\discord-ipc-N`.** Tests serve a fake Discord on their own pipe prefix.
- **Autostart and self-install tests** use a throwaway `HKCU\Software\IssunTests\<guid>` and a temp folder, never the real Run, Uninstall key or `%LOCALAPPDATA%\Programs\Issun`.
- **Tailscale: read-only commands only** (`tailscale status --json`, `tailscale funnel status --json`, `tailscale debug prefs`). Funnel and Run unattended change only when the owner clicks, and tests inject a process runner.
- **No secrets anywhere.** Never read `C:\Users\links\Python Scripts\.env`. No key or tailnet name in code, tests, fixtures, logs or commits (fixtures say `example-tailnet`). The built-in Discord ID is the only ID in the code. Check a secret by its `.Length`.
- **Never enable or start the `Ammy Relay` task**, which would put a second receiver on 8787.
- **Don't change Tailscale or `cloudflared` state** unless the owner asks.
- **Anything touching live state runs from PowerShell, not the Bash tool**, whose writes to `%APPDATA%`/`%LOCALAPPDATA%` don't land and whose view of `issun.log` is stale.

## Telling builds apart

Since Dec 17, 2026, Issun's version is the date of the commit it's built from, with the dev label, such as `2026.12.17-dev` (global CLAUDE.md, "Versions are dates"), and Issun has no build number, as the owner asked that day: "take the build number OUT". A day's later releases add their number after the date, such as `2026.12.17.1-dev`, as the owner asked the same day: "i want 2026.12.17.1-dev". `.github/version.sh` takes the date from `git log -1 --format=%cd --date=format:%Y.%m.%d HEAD`, asks `.github/day-number.sh` for the day's number, which it counts from the release tags on origin, and passes the date with the number as `-p:VersionPrefix=`, such as 2026.12.17 or 2026.12.17.1. The SDK makes the file version from it. `<VersionSuffix>` in `Directory.Build.props` is the label, the only part a person sets. CI also passes `IssunCommit`, the short SHA, which ties a build to its commit. A build without one is `0.0.0-dev (local)`, and `tools/install-local.ps1` and `tools/sandbox/run.ps1` pass the prefix, from `tools/version-prefix.ps1`, and the commit themselves.

| Where | Looks like |
|---|---|
| `IssunInfo.Version`: the window, Settings › Apps, About Issun on the Mac | `2026.12.17-dev` |
| `IssunInfo.Wire`: `GET /version`, the `X-Ammy-Relay` header and the log's `[init]` line | `issun 2026.12.17-dev (a1b2c3d)` |
| Uptime-log stamp | `[issun 2026.12.17-dev (a1b2c3d) / app 2026.12.17-dev (e4f5a6b)]` |
| Release | named `Issun 2026.12.17-dev`, tag `v2026.12.17-dev-a1b2c3d`, files `Issun-2026.12.17-dev-a1b2c3d.exe` and `-mac.zip` |
| A day's second release | named `Issun 2026.12.17.1-dev`, tag `v2026.12.17.1-dev-a1b2c3d` |
| Explorer → Properties | File version `2026.12.17.0`, and `2026.12.17.1` for a day's second release |
| The Mac app's bundle version | `2026.12.17`, and `2026.12.17.1` for a day's second release |

Two builds can still share a version, such as one made with the tools and a release made later that day from another commit, so whatever compares builds reads the commit too: self-install keeps it as `IssunCommit` beside `DisplayVersion` in the Uninstall key, and the phone's update line reads Ammy's `app_commit` (`PhoneDiagnostics.RecordCommit`). Only a build with a commit, from CI or the tools, is a release build (`IssunInfo.IsRelease`), which installs itself and points Windows' startup entry and the Start menu at itself. Builds before Dec 17, 2026, read `0.1.0 (<build number>)`, and Ammy's read `1.0 (<build number>)`. Issun's window shows the phone's version as the phone sends it, so an Ammy build from before then shows its build number there.

Ammy checks only that `X-Ammy-Relay` is present. Never write the current version in this file. Ask `/version`.

## Where state lives

Never beside the .exe.

| What | Where | Notes |
|---|---|---|
| Settings | `%APPDATA%\Issun\settings.json` | Holds the key in plain text. Written atomically. |
| Log | `%LOCALAPPDATA%\Issun\issun.log` | Moves to `.old` past 5 MB. One thread writes it (`LogFileWriter`), and lines still queued are written before Issun ends. |
| Uptime log | `%LOCALAPPDATA%\Issun\uptime.log` | relay.py's history merged in ahead of Issun's. |
| Uploaded covers | `%LOCALAPPDATA%\Issun\art_cache\` | 60 newest kept. |
| Autostart | `HKCU\...\CurrentVersion\Run`, value `Issun` | `"<exe>" --background`. It honors Task Manager's Startup switch. |
| The program | `%LOCALAPPDATA%\Programs\Issun\Issun.exe` | Self-installed. |
| Apps entry | `HKCU\...\CurrentVersion\Uninstall\Issun` | No Publisher. |
| Window state | `%LOCALAPPDATA%\Issun\window.json` | Whether the tray hint and setup have shown. |

- **Settings**: a missing file is a first run (fresh key, setup window opens). An empty key gets one generated. **A value of the wrong type costs only itself** (a port as `"87o7"`, `"yes"` for true). Its default is used, a `[config] WARNING` names it, the key and the rest load, and the file is left as written. Nulls are defaults. A key written as a number is used as written. A key that's `true`, an object or a list gets a new key and keeps the rest, with the file moved aside first. A file that isn't a JSON object is moved aside to `settings.json.bad-<timestamp>`, never overwritten, and the log says loudly the source needs the new key.
- **The port** is chosen when a settings file is made: 8787 if nothing is using it, else the first free port from 8788 to 8886 (`SettingsStore.NewPort`, which asks `PortProbe`), and 8787 if none is. A file that exists keeps its port. Since Dec 16, 2026, only an edit to the file changes it (the owner: "automatically and invisibly choose a free one at setup or something, and make it editable in the settings file only"). A save through `IssunHost.UpdateSettingsAsync` keeps the port Issun started with. The window shows it in a Port card under Key, and Settings has no Port field. A port that's taken later is the receiver's InfoBar, which says how to change it, and the host tries the port again every 15 s. The receiver's own words, in the log and the tray, give only the cause (`ServerStatus.PortUnavailable` tells the InfoBar to add the advice).
- **The key**: 32 characters of `[A-Za-z0-9]`. Logs give its length, never its value. An empty key refuses every authenticated request. The comparison is constant-time.
- **Autostart** is the HKCU Run key, not a Scheduled Task and **never a Windows service**, because Discord's pipe belongs to the interactive session. `RepairIfMoved` repoints the entry when Issun runs from a new path. **Local builds never point it at themselves**, by `Enable` or `RepairIfMoved`, as they never install or touch the Start menu entry.
- **Tailscale's state is Tailscale's.** Issun reads the MagicDNS name (which is `PublicBase`), Funnel status and Run unattended. It changes nothing unless the owner clicks **Turn on Funnel** or **Turn on**. While Tailscale is installed but not connected, Issun reads it again every 15 s.
- **Issun installs itself** (`SelfInstall`): a release build opened from anywhere else asks a running Issun to quit (`Local\Issun-<SID>-quit`), renames the installed .exe to `Issun.exe.previous`, copies itself in, registers the Apps entry, starts the installed copy and exits. Local builds never install.

## The setup window

Opens by itself on a first run, once, and from **Set up again** after. Microsoft's wizard structure (design library, `microsoft/windows-setup-wizards/`): no welcome page, a Title-style main instruction per page, Back, Next and Cancel (Cancel on every page, and Next is Finish on the last), and **Skip on every page, labeled Skip**, which moves on without the page's check. The buttons are in a command area under the pages, arranged as WinUI's ContentDialog arranges its own: the page on `ContentDialogTopOverlay` above a line in `ContentDialogSeparatorBorderBrush`, the buttons on the window's Mica. Pages slide with WinUI's horizontal slide in a `Frame` (Next and Skip from the right, Back from the left). Every step logs as `[setup]`. **No Discord page**: the owner had it removed on Nov 16, 2026 ("remove the first page (discord) from setup"), with Open Discord and Next's connection check. Don't bring it back without asking.

1. **Tailscale**: install (`winget install --id Tailscale.Tailscale --exact`, by id, else the download page), Turn on Funnel, Run unattended (`tailscale set --unattended`). Not installed, the card is the owner's title, "Tailscale isn't installed", with an accent **Install** on the right and nothing else: no command, no Check again (Nov 16, 2026). Opening setup asks Tailscale afresh, as arriving from another page does. Next refreshes and stays with an error unless Tailscale has this PC's address and Funnel is on for Issun's port. While it waits, Next shows a 16 px ProgressRing and is disabled. The other cards' words wait for the owner (Queued work, item 1).
2. **Connect your relay** (its log lines still say Connect your source): the source's live status first, a card titled Status with "Waiting..." and a ProgressRing at its right until a source checks in, then "Connected" alone, since the owner asked on Dec 17, 2026, to "remove the checkmark from the "status" card"; the QR code; the endpoint as an editable field (filled from Tailscale; sets only what the QR code contains, nothing saves it; a reload button redraws the code); the key as ● dots with Show, Copy and **New key** (no confirmation); and the port, which can be selected but not edited. **The main window's Connect your relay is the same control** (`Views/PairingCards` on `PairingViewModel`), so a change to one is a change to both (the owner: "favor the setup screen").
3. **Start with Windows**, ticked by default on a first run, Yes and No radio buttons, Next labeled "Finish".

**The QR code** is plain JSON `{"endpoint": "...", "key": "..."}` (`PairingCode`), black on white in light theme and white on black in dark, error correction M. Either value may be left out. It isn't a link, so it doesn't name an app. **Blurred until Show, by MetaMask's numbers**: 8 while hidden, and 4 at 30% opacity while out of date. The blur is animated through Win2D's `GaussianBlurEffect` (never a cross-fade) over `ControlNormalAnimationDuration` on Point to Point (0.55, 0.55, 0, 1). The dim fades linearly at `ControlFasterAnimationDuration`, and nothing moves when Windows' animation effects are off. A transparent Image of the sharp code is underneath, for UI Automation. Research in the design library, `cross-platform/secret-blur-values/`.

Both windows' columns stop at 1000 epx (Windows Settings' width), centered when wider. `WindowFit` sizes each window's inside in epx and adds Windows' own title bar and borders, read from the window, and `--screenshot` renders at the same inside width. Setup's inside is 600 by 800, so its tallest page, Connect your relay, shows whole without scrolling, as Microsoft's wizard guidance asks. It can't go below 560 wide, where its four buttons fit. On a work area too short for it, the window shrinks and the page scrolls.

## WinUI 3 specifics

Moved from WPF on Nov 12, 2026 (Windows App SDK 2.6.5, referenced whole for the Community Toolkit's SettingsCard). What has no direct WinUI equivalent:

- **Tray**: `Tray/TrayIcon.cs`, Shell_NotifyIcon on a hidden untitled window, a Win32 popup menu that follows dark mode. Its icon is the frame for the scale of the notification area's display, read from that display and checked again on each DPI, display and setting change and whenever the pointer moves over the icon. It also receives `WM_QUERYENDSESSION`, answered yes at once, and `WM_ENDSESSION`, where Issun stops and ends its process once Windows has decided. A canceled shutdown leaves it running. **Closing the main window hides Issun to the tray, and Issun keeps running.**
- **Message boxes** are `MessageBoxW` (`DesktopShell.Message`, `AskYesNo`), and the file dialog is `GetOpenFileNameW`.
- **Every binding is x:Bind**, and visibility comes from `Views/Converters.cs` (class `Bind`). A `Command` whose CanExecute depends on state names its view model and is requeried when that changes (no CommandManager).
- **A `v:Bind.Present(...)` binding has `FallbackValue=Collapsed`**: x:Bind skips a function whose argument turns null, so without it a cleared message stays on screen, empty.
- **The main window's InfoBars are `Views/ProblemInfoBar`**, an InfoBar that opens while it has a message and is collapsed otherwise, since a closed InfoBar keeps its margin. It makes the message selectable through the template, because InfoBar has no property for it: WinAppSDK 2.6.5's template draws the message in a TextBlock named Message. If a later template renames it, the message stops being selectable and the log says so.
- **InfoBar lays out a message with nothing beside it vertically** (InfoBarPanel.cpp treats a panel with one item "as vertical"), so content under it starts 18 epx below the message. The Tailscale InfoBar's buttons sit 16 epx from its right edge and 18 above its bottom, the space the template leaves around its own action button.
- **Screen readers hear what changes away from focus.** A line with `v:Announce.Changes` (`Views/Announce.cs`) sends its words, when they appear or change, as the UI Automation notification WinUI's InfoBar raises. `ErrorLine` sets Assertive, so every error line has it. A status line whose words change (Saved, Copied, Funnel's output) sets Polite itself. Connected and Waiting... (PairingCards) and setup's page titles (SetupView) are announced from code, since their words don't change. WinUI's InfoBar raises its own notification as it opens, and the main window's InfoBars are WinUI's.
- **Narrator's heading keys** move between the section headers, which are headings at level 2 (`SectionHeader`), as Nuzzle's are. Each setup page's title is a heading at level 1 (`PageTitle`). The sandbox test checks both.
- **Covers** are fetched as bytes and decoded on the UI thread (`Views/Images.cs`).
- **Copy keeps its text out of clipboard history and the cloud clipboard** (`DesktopShell.CopyAsync`), because the key is a secret and the endpoint and the log name the tailnet. Tuner's `MainView.CopyAsync` is a copy, kept in step by hand.
- **Theme**: `--theme` sets `Application.RequestedTheme` in App's constructor, and `AppTheme.IsDark` asks Windows directly for the QR colors.
- **Settings rows** are the toolkit's `SettingsCard` and `SettingsExpander`. Rows that can't be are Borders in the `Card` style using SettingsCard's resources. SettingsCard has no Invoke pattern (toolkit issue #391). A setting that waits for Apply is a CheckBox in a SettingsCard with `ContentAlignment="Left"`, its name the check box's label, as the toolkit's sample and Windows Terminal place one. Start with Windows in the main window waits for Apply, like the settings above it, and the tray's item and setup's Yes and No apply at once.
- **No colored status dots**, anywhere: the owner had them removed on Nov 16, 2026 ("remove the colored dots gimmick from everywhere in the app"). A status row is its name and its words (`StatusLine` is the words alone). The success mark beside Connect your relay's "Connected" stayed ("keep the checkmark for now") until the owner asked on Dec 17, 2026, to "remove the checkmark from the "status" card", on Windows and the Mac.
- **The .pri must be named `resources.pri`** (`ProjectPriFileName` in `Issun.csproj`), or a renamed copy doesn't load its XAML.
- **Single file** needs `EnableMsixTooling` (no MSIX is made). Trimming isn't an option.

## The Mac app

Issun for the Mac has been on `main` since Dec 17, 2026, when the owner said yes to merging the `mac-app` branch, so every release has it. It's a SwiftUI menu bar app for macOS 15 and later in `src/Issun.Mac`, made into an Xcode project by XcodeGen from `project.yml`, in Swift 6 language mode, with the bundle ID `com.local.issun`. The receiver is a program of its own, `issun-receiver` in the app's `Contents/MacOS`. It's `src/Issun.Receiver` on Issun.Core, compiled with Native AOT for Apple silicon and for Intel and joined with lipo. The app and the receiver talk over standard input and output, one JSON object a line (`ReceiverProtocol.cs` and `ReceiverLoop.cs` in Issun.Core, `ReceiverEvent.swift` and `Receiver.swift` in the app). The receiver stops when the app quits or closes its input, and `receiver.lock` keeps it to one receiver for each person on the Mac. If the receiver is still running five seconds after the app asks it to stop, the app sends it SIGTERM. The receiver then logs `[receiver] stopped by SIGTERM` and ends with status 143 through `Environment.Exit`, because since .NET 10 a SIGTERM alone ends a program without raising ProcessExit, where `Log` writes its last lines. The app's own log lines go to the receiver's log.

- **It's laid out as Mac apps lay out the same things**, not as the Windows window is laid out. It has a menu bar extra with what's playing, a Settings window with General, Source and Diagnostics panes, a setup window for the first run, and About Issun. The owner kept this layout on Dec 16, 2026: "i'll just go with the layout you made since i don't really know macos app etiquette". The mockup it started from is on the orphan branches `mac-mockup-lab` and `mac-mockup-before`.
- **What's wrong shows only while it's wrong**, as on Windows. Discord, the receiver and Tailscale each get a row at the top of General and a line in the menu. While the receiver isn't running, the app's own reason takes the receiver's place. Source starts with Status, and its Port row under Key can't be edited. `StatusText.swift` has the same rules and words as Windows' `StatusText.cs`, kept in step by hand.
- **Where state lives.** Settings are in `~/Library/Application Support/Issun/settings.json` and the logs in `~/Library/Logs/Issun`. Discord's socket is `discord-ipc-0..9` in the temporary folder, where Discord's own library looks (`DiscordIpcClient.Mac.cs`). Tailscale's command is looked for on the PATH, in `/usr/local/bin` and `/opt/homebrew/bin`, and in Tailscale.app. Issun starts at login as a login item (`SMAppService.mainApp`). Run unattended and installing Tailscale stay Windows' own.
- **There's no Mac here.** Swift compiles only in CI, so read a Swift change closely before pushing it. CI's `mac` job runs Issun.Core's tests, builds the app for both kinds of Mac, and runs the UI tests once in dark and once in light (`run-mode.sh`). They save pictures of every window from the demo to the `issun-mac-pictures` artifact. On a branch the job runs only from `gh workflow run "Build and release Issun" --repo kaydenpmd/Issun --ref <branch>`.
- **It's distributed as a zip** in the same GitHub Release as the .exe, ad hoc signed and not notarized, the owner's "method 1" of Dec 16, 2026. The release notes say how to open it the first time with Open Anyway. A release whose Mac job didn't pass has no zip and says so, and the site keeps offering the last zip it had.

## relay.py's gotchas, preserved, and where they live now

Ammy's CLAUDE.md points here for these. Full stories in `HISTORY.md`.

- **The playhead anchor is paired with the push's arrival time, never the clock.** `IActivityBuilder.Build(track, observedAt, ...)` takes `observedAt` from `IPhoneState.Get()`'s `UpdatedAt`. **Never pass it the clock** (the rubberbanding bar, relay 1.2.1). A regression test pins it. A constant repeating drift in `[playhead] re-anchored` is a clock, not a measurement. The `Playhead` forward-correction rule has never fired, and it's kept in case it's needed.
- **A rejected payload is not a dead socket.** `DiscordRejectedException` (the connection is fine, so retry once with the optional fields dropped, then record the intended payload as sent) and `DiscordConnectionLostException` (log, dispose, wait `LostDelay`, reconnect) are **two catch clauses. Don't merge them.** Log the refusal itself. Optional fields dropped: `DetailsUrl`, `StateUrl`, `LargeUrl`, `LargeText`, `StatusDisplayType`, `name`. `IPresenceWorker.Current` is what Discord accepted.
- **Two characters minimum** for `details` and `state`: `DiscordText` pads with U+2060, counts code points, substitutes `Unknown` for blank, and logs the padding once per distinct value.
- Issun writes the IPC wire format itself (modeled on pypresence 4.6.2's `payloads.py`): `type` 2, `status_display_type` on the wire as 0/1/2.
- **`X-Ammy-Relay` is on every response**, errors included, since Ammy tells Issun's 404 from Funnel's by it.
- **`/health` returns exactly `ok`.**
- **A GET never performs a lookup.** `GET /now-playing` is a projection, never the raw push. Artwork, links and explicitness come only from the caches.
- **`/art/` is unauthenticated**, because Discord's CDN can't send a header. Filenames are the first 20 hex characters of `sha256(TrackText.Key)`, and `UploadedArtPath` accepts only a bare `.jpg` directly in `art_cache`. Uploaded covers use `https://<tailscale dns name>`.
- **127.0.0.1 only**, through Kestrel, not `HttpListener` (http.sys matches the Host header, and a wildcard prefix needs admin).
- **Links only ever come from the exact store-ID lookup.**
- **The gap-log wording is data**: "phone silent, relay up throughout", "relay was down for ... of it", "— the path failed, not the app", "relay" included. `Summarize()` reads "gap HH:MM:SS", "phone silent", "stopped checking in" and both kinds of start, so new words go after those, never in their place. **Don't split the log per version.**
- **Diag values follow Python's types** (`isinstance(x, int)`, and a bool isn't an int), and flag changes render with Python `repr`.
- **`seq` is milliseconds since epoch.** An absent `seq` always applies, as do `RELAY_SECRET`/`X-Relay-Secret`, still read.
- **Don't transcribe config from screenshots.**
- Timing (`Timing.cs`): gap threshold 90 s, idle timeout 90 s, minimum push gap 3 s, seek tolerance 10 s, settle window 6 s. `ArtMinScore` 0.35.

## Where Issun deliberately differs from relay.py

If this list and the code disagree, the code is right, so fix this file.

- **Check-ins are atomic**: `CheckinProcessor.Accept` holds one lock over the whole check-in, so a near-simultaneous second push can't log a false gap.
- **A relaunch supersedes the old `seq`**: uptime fell further than `seq` did, by more than `SameProcessSlack` (5 s). Sessions are superseded, never stacked.
- **A phone clock jumping back** (`seq` more than 60 s older) resets and logs, where relay.py dropped every push.
- **A check-in is any authorized push**, applied or dropped (`LastCheckinAt`). `UpdatedAt` moves only when a push is applied.
- **"Discord not reachable" is throttled**: logged on a change of reason and at most every 10 minutes.
- **Artwork resolves while Discord is disconnected**, and concurrent resolves for one track share a request.
- **Missing config never stops Issun.** Settings apply live, and a taken port is an InfoBar (`PortInUseException`) where relay.py printed a traceback.
- Since build 48, in the uptime log:
  - **a process older than the gap plus 20 s stayed up** (`UptimeLog.InFlightSlack`);
  - **no failed pushes through a gap is a suspension**: "— suspended, no pushes failed";
  - **Ammy's Stop** (`playing: false` with no diag, from a source that has sent diag before) reads "stopped on the phone";
  - **a death names when the dead process last ran** ("— it died, last ran HH:MM:SS engine=yes|no"), and issun.log gets the previous run's journal once per launch (`[keepalive] previous run ...`, `[keepalive] journal: ...`). Build 167's other diag fields print beside the counts they explain.
- **A restart that brings a different app build reads "— updated, <old> -> <new>"**, not "it died" (Nov 15, 2026), because an install ends the process it replaces. It applies only between two builds the source named, and a stop before the gap still takes priority. It claims no death either way, since a long gap ending in a new build may include one before the install, and a same-build reinstall (a SideStore refresh) still reads "it died".
- **A restart on a new boot reads "— the phone restarted, devup <old>s -> <new>s"** (Nov 16, 2026), because a phone restart ends every app on it, and Ammy's `device_uptime_s` (`systemUptime`) goes back only then. The new reading must be below the old and within the gap plus `InFlightSlack`. A stop or an update still takes priority, and a snapshot without the field keeps "it died".

## CI and releases

`.github/workflows/build.yml`, bash throughout, has three jobs: `build` on `windows-latest`, `mac` on the `xcode-27` runner (The Mac app) and `release` on `ubuntu-latest`, which waits for both. Both build jobs install the .NET SDK that `global.json` names, the newest .NET 10 SDK, and every `dotnet` command keeps to it, so each release includes the newest .NET 10 runtime. Without `global.json`, `dotnet` takes the newest SDK on the runner, which was .NET 11's on Dec 17, 2026. **Every push to `main` that changes more than Markdown is a release**: tests, the single-file .exe, a GitHub Release whose notes are the commit message minus trailers, plus the full SHA, the .exe's SHA-256 and SmartScreen instructions, and the Mac app's zip with its SHA-256 and Open Anyway instructions when the Mac job passed. So **write the commit message for whoever reads the release notes**. The release notes go out without the owner checking the wording, and since Dec 5, 2026, new interface text does too. A change to text already in the window still waits for the owner's yes (global CLAUDE.md, "Interface text"). `workflow_dispatch` from another branch builds without releasing. A version with a label, such as `-dev`, is a pre-release, and taking `<VersionSuffix>` out of `Directory.Build.props` ends that. One run on main builds and releases at a time (the workflow's `concurrency`), because each release pushes the site's `site.json`, and each build reads the tags of the releases before it for the day's number. A run on another branch releases nothing and has a group of its own. `.gitattributes` keeps shell scripts LF, because the Windows job sources `.github/version.sh` with bash. The release job then adds the release to Issun's page on apps.kaydenpmd.net: it runs kaydenpmd/apps' `scripts/build_site_app.py` with this repository's `site.config.json`, Issun's listing, and pushes `public/site.json` there with the `SOURCE_DEPLOY_KEY` secret, the private half of the deploy key "Issun CI: publish to site.json", which can push to kaydenpmd/apps and nothing else (made Dec 17, 2026). A change to `site.config.json` alone releases nothing and goes out with the next release. Read the run after a push (`gh run list -R kaydenpmd/Issun`). The repo is public, which keeps Windows runner minutes free. **Don't push a change to `.github/workflows/` while an earlier push's run is still releasing**: on Nov 16, 2026, build 177's release step got a 403 when such a change was pushed mid-run, probably because the token may not tag a commit whose workflow files differ from main's (HISTORY.md, same date).

## The site's pictures

Issun's page on apps.kaydenpmd.net shows the Windows desktop and the Mac window, in dark mode, with the demo's songs. After a release that changes what either window shows, take the pictures again from that release's commit and put them on the site as kaydenpmd/apps' CLAUDE.md says ("Updating Issun's pictures"). A release that changes only the version needs no new pictures (global CLAUDE.md, "App screenshots stay current").

- **Windows.** `pwsh tools/sandbox/run.ps1 -Steps listing -Screen 1440x900`, from PowerShell, saves `out\listing\main-screen.png`, the sandbox's whole desktop in Windows' dark theme. The sandbox takes this PC's scale, so at 150% the picture is 2160 x 1350. `-NoBuild` reuses the .exe the last run published. `test.ps1` is DPI aware, because at 150% it read the screen as 1440 x 900, so its pictures were the screen's top-left corner and its size checks failed windows that fit (HISTORY.md, Dec 17, 2026).
- **The Mac.** CI's Mac job runs `testListing` in each appearance and uploads the pictures as the `issun-mac-pictures` artifact, kept for 7 days. The site's picture is `dark/listing-screen.png`, the whole screen, cut to 16:10 from the top so the menu bar stays, in a size the site's `mac` class takes.

## Updating the installed copy

Since Dec 17, 2026, Claude updates the installed copy without asking first, although it stops the live receiver for about 6 to 8 s, as the owner said that day: "i really don't care if you interrupt my superfluous discord status for 2 seconds instead of making me manually type yes every time claude". If Claude Code's auto mode refuses the install, as it refused one on a yes passed on from another session on Dec 12, 2026, ask the owner in that session. Run `tools/install-local.ps1` (CI's own publish command, tests first) from PowerShell, not the Bash tool. It builds HEAD and names the build by HEAD's commit, so run it before committing anything else, such as notes, or the build gets a commit no release has. What it does, and what to do by hand if it can't:

1. Publish (or `gh release download` and check the SHA-256 against the release notes).
2. **Rename** the running `%LOCALAPPDATA%\Programs\Issun\Issun.exe` to `Issun.exe.<old commit>.bak`, or `Issun.exe.b<old build>.bak` for a build from before Dec 17, 2026 (Windows allows renaming a running .exe, not overwriting it). That's the rollback too.
3. Copy the new .exe in and check its hash.
4. Stop the old process **by the process ID noted before the rename** (`Get-Process` still reports the old path afterwards), then start the new one with `--background`.
5. Ask `/version`, and check `[rpc] connected to Discord` and the phone's next check-in in the log.

If the script stops at "tests did not pass", run `dotnet test` at normal verbosity. A flaky test failed twice there before Dec 17, 2026, name unknown, and the script reads only "Passed!". It may have been `RelayServerTests.A_client_that_half_closes_mid_body_is_logged_as_normal`, which timed out in CI from November until its fix of Dec 17, 2026 (HISTORY.md, "Why the half-close test failed"). Record each install as a line at the end of `HISTORY.md`. Deleting old `.bak` files is the owner's call.

## Distribution: the Microsoft Store (decided Nov 12, 2026)

"for now, only store, and winget piggybacking off of store": an MSIX package the Store signs and updates, found by winget through `msstore`. Not yet packaged (the `winui3-spike` report, question 6, shows how). The unsigned .exe on GitHub goes on until then. The Store needs a privacy policy and Discord and Tailscale named early in the description. Since Dec 5, 2026, the listing, description and policy are Claude's to write (global CLAUDE.md, "Public-facing text"). MSIX replaces `SelfInstall`, the Run key (a StartupTask) and the Apps entry, and redirects AppData writes, which matters for moving settings across. Research details in `HISTORY.md`.

## Queued work

Take the top item unless told otherwise.

1. **The Tailscale page's cards.** The owner asked to talk their text through ("[let's talk about it]" on the wording page, Nov 18, 2026) and hasn't answered whether Check again stays on the Tailscale card. Their text is already in the window, so a change waits for the owner's yes.
2. **The low findings of the review of Nov 27, 2026**, which build 214 didn't fix (`C:\Users\links\Repos\Kayden's PC\reviews\2026-11-27-plugin-reviews.md`, sections issun-review-ui, issun-review-platform and issun-design). Most change what people see or hear, so each goes to the owner first.
3. **Review findings still open**, from the Sept 23 review: check whether any `UptimeLog` verdict problems remain beyond the three build 48 fixed.
4. **Later, only when asked: several of the owner's PCs backing each other up** (Nov 14, 2026, "future feature"). The open questions are in `HISTORY.md`, Queued work item 3. It's design-heavy, for a session of its own.
5. **Issun for Linux.** The owner asked for a "linux version!" on Dec 17, 2026. It installs as a Flatpak, and it follows both desktops, so it's a GNOME app on GNOME and a KDE app on KDE, as the owner answered that day: "flatpak" and "both". The design library's `linux/` folders, which `linux/gnome-and-kde/NOTES.md` lists, have what each desktop asks of an app like Issun and pictures of each desktop's own apps, from the lab on the orphan branch `linux-lab`, which is never merged. Claude's plan of Dec 18, 2026, waits for the owner's yes, and nothing is built yet. The plan is one Flatpak on KDE's runtime with a GNOME window in Python and GTK 4 and a KDE window in C++ and Kirigami, both running `src/Issun.Receiver` (HISTORY.md, Dec 18, 2026). Where people get it is open. Asked to choose Flathub or the GitHub releases, the owner asked "can't be both?". **Claude doesn't write a Flathub manifest, a Flathub pull request or any text for one**, because Flathub's Generative AI policy bars all three. A Flathub listing would be the owner's to write and submit. Flathub's reviewers may still refuse Issun, for its AI-written code, its daily dev builds, its need for Discord and Tailscale, or its short history. Without Flathub, CI can still give people updates, from a Flatpak file on each release that points at Issun's own Flatpak repository.
6. **Later, only when asked: games, from senders of the owner's own.** On Nov 19, 2026, the owner saved an idea for later: "more apps to pair with issun, like a wii relay and ps3 3ds etc / so showing off the openness myself and using it for games in addition to music". The owner hasn't decided which consoles come first, how each would report what's running, or what the senders are called. For now, `ActivityBuilder` sends every activity as type 2, Listening, so Discord would show "Listening to" for a game. When a push has no catalog ID and no cover of its own, `ArtworkResolver` searches iTunes for a song with the push's title, artist and album, so a game may get an album's cover. On Dec 18, 2026, the owner added: "i think i would want to make ammy search instead of issun. like, take the itunes functionality out of issun". Ammy would then send each song's cover and links, and Issun would show what a sender sends. They also asked to "standardize the way issun receives things". Discord's client keeps one activity for each connection to it and sends at most one Playing activity. In two live tests on Dec 18, 2026, with music on one of Issun's connections and a game on another, the owner's profile in Discord's iPhone app showed only the game, whichever went up first, and showed the music again when the game cleared. Whether anyone can see both at once is still open (design library, `discord/rich-presence-card/NOTES.md`). An app can set four of Discord's seven activity types: Playing, Listening, Watching and Competing. The owner wants a Discord application for each, "to cover exactly every available type. in case someone wants to do errthang at once", and made Issun 2, Issun 3 and Issun 4 on Dec 18, 2026. Their IDs are in `local/discord-applications.md`, out of the repository until the owner chooses what to do about the Developer Terms' line on credentials in open source projects. Over IPC, each takes any of the four types. HISTORY.md, Dec 18, 2026, has the rest.

**The live test**, still partway: 1 to 4 and 7 passed (builds 23 and 34). Still to check are 5, a skip updates presence, 6, a pause clears it, and 8, a few days of `uptime.log` continuing the relay-era history. Record results with the version and commit in `HISTORY.md`.

## Working with the owner

Limited coding experience: comfortable running commands and reading output, not writing code. Concise, concrete instructions. When the owner has to run something, give **one command at a time**.

The owner wants Claude to do the work: "the more you can do the better (to an extent lol)". Run the commands, commit, verify with a real check, and bundle the obvious adjacent work. **Confirm first** anything outside the repo or hard to undo: deleting, spending money, or touching the live setup (Tailscale Funnel, port 8787, `cloudflared`, the `Ammy Relay` task, `C:\Users\links\Python Scripts`). Updating the installed Issun needs no yes since Dec 17, 2026 ("Updating the installed copy"). The repo is `kaydenpmd/Issun`, public. **Git is Claude's to run**, and pushing to `main` is routine, but a push is a release.

**Verify, don't assert.** Read the file, the log, the CI run, and probe the live URL. When the owner says something works, believe them and go look. When restating what the owner said, use their words. **The owner's live test is the instrument** for anything involving the phone, Discord or the tunnel.

## Checked against

The global CLAUDE.md's "Rechecks against new rules" lists the rules. Each line gives the rule's version, the date Issun was checked against it, and what was left, with the reason. HISTORY.md, "Dec 11, 2026: build 219, and the recheck against the current rules", says what the check found and changed, and its entry of Dec 12, 2026, what build 222 did about what was left.

- Writing rules for everything Claude writes, Nov 26, 2026: checked Dec 11, 2026, in this file, the README, the release notes, every string the window shows or speaks, the log lines and the code comments. Vale's notes config found 31 errors and 79 warnings in this file before, and 21 errors and 31 warnings after, in quoted log text and in wording kept on purpose (HISTORY.md, Dec 11, 2026). The comments the sweep of Nov 27 to Dec 2, 2026, didn't reach follow the rules since Dec 12, 2026 (5b11a7b), and so does the release notes' SmartScreen line, since build 222. Left: the log lines, which are data ("Rules every module follows"), and HISTORY.md's entries, the commit messages and the published releases, which stay as written.
- One line per paragraph, Nov 18, 2026: checked Dec 11, 2026, in this file, the README and the release notes' text in `build.yml`, which had one line per paragraph already. HISTORY.md stays as written.
- American dates, Dec 7, 2026: checked Dec 11, 2026. `convert_dates.py` made 36 dates in this file American, and on Dec 12, 2026, the dates in the code comments became American too (5b11a7b). Since build 222 the window's times and dates use the formats set in Windows. Left: the log's stamps and the dates in log lines, which are data, and HISTORY.md's entries, the commit messages and the published releases, which keep theirs.
- American spelling, Dec 11, 2026: checked Dec 11, 2026. This file's British spellings are American, and the window's text had none. On Dec 12, 2026, the code comments' spellings became American (5b11a7b), apart from two the pass missed, "normalises" in `PyUrl.cs` and "re-serialised" in `DiscordWireTests.cs`, which change with the next real change to the code beside them. Left: the log lines keep theirs, such as "colour settings", and so do the sandbox test's checks, such as "greyed out", and names in the code, such as `Normalise`.
- The `commit-msg` hook with vale-ai-tells, Nov 26, 2026: checked Dec 11, 2026. The hook in `.git/hooks` is the same file as Ammy's, and it checked this recheck's commits.
- Public-facing text is Claude's to write, Dec 5, 2026: checked Dec 11, 2026. The README had been the name only since Nov 3, 2026, for the owner to write, and it now says what Issun is, what it needs and how to install it. The GitHub About box has had a description since Dec 11, 2026, after the owner's yes, and the release notes' SmartScreen line follows the writing rules since build 222.
- Interface text, and the rulebook it points to, Dec 18, 2026: checked Dec 11, 2026, in every string the window, setup, the tray and the message boxes show or speak. Build 219 has the 11 placeholders' words, and build 222 the changes to text already in the window that the owner said yes to on Dec 11, 2026. Build 224 makes the "Couldn't start" card's words selectable, and build 225 takes the page title out and gives the headings levels for Narrator, after the owner's yes of Dec 12, 2026. Checked again on Dec 16, 2026: the rulebook's changes since Dec 7, 2026, are its section on Google's rules for Android, which doesn't apply, and its rule and mistake about the owner's Windows text brought to the Mac, which the Mac app on the `mac-app` branch follows ("Set Up Again…", "New Key"). Checked again on Dec 18, 2026: the rulebook's change that day adds GNOME's and KDE's rules for Linux apps, and Issun's text is all for Windows and the Mac until its Linux version (Queued work, item 5). Left: the Tailscale cards' text waits for the owner (Queued work, item 1).
- Code gets a check too, Nov 26, 2026: checked Dec 11, 2026. Simplify passes went over the code changed on Nov 27 and 28, 2026 (HISTORY.md), and build 219 changed only strings, comments and the sandbox test's checks. `/simplify`'s four angles went over build 222's code, and its findings are in that build (HISTORY.md, Dec 12, 2026). On the `mac-app` branch, they went over the Mac app's change of Dec 16, 2026, and 09f6417 has the fixes (HISTORY.md, "Dec 16, 2026: Issun for the Mac, on branch `mac-app`").
- The review skills, Dec 17, 2026: checked Dec 11, 2026, against the WinUI plugin's review of Nov 27, 2026. The findings it confirmed, seven of them, are fixed in build 214. The plugin's update to 0.8.0 since then removed a skill and narrowed where the others apply, and didn't add review rules (Kayden's PC's HISTORY.md). On the `mac-app` branch, SwiftUI Pro and Swift Concurrency Pro went over the Mac app on Dec 16, 2026. Commit a2b7b36 has SwiftUI Pro's fixes, and Swift Concurrency Pro found nothing. Checked again on Dec 17, 2026, when the rule added the WinUI analyzer to each app project: `src/Issun/Issun.csproj` has Microsoft.Windows.SDK.BuildTools.WinUIAnalyzer 0.8.0, and its five WUI2010 warnings, nested x:Bind paths with no FallbackValue in `MainView.xaml` and `SetupView.xaml`, are fixed. Left: the low findings (Queued work, item 2).
- A project's CLAUDE.md is the present; HISTORY.md is the past, Nov 15, 2026: checked Dec 11, 2026. "Where things stand" says what's true now, and the story of the wording page's answers is in HISTORY.md (Nov 18 and Dec 4, 2026).
- Log everything during development, Nov 15, 2026: checked Dec 11, 2026. Every line goes to `issun.log` with its time. Each run starts with `[init] issun <version> (<commit>)`, and what people do in the window and setup logs as `[ui]` and `[setup]` lines. Since build 222 one thread of its own writes the file (`LogFileWriter`), as Tuner's Windows app does, so the window never waits for the disk. Lines still queued are written before Issun quits and before a fatal error ends it, and a line that can't be written is counted in a `[log]` line before the next one that can.
- Keep every project level, Nov 26, 2026: checked Dec 11, 2026, against Ammy, Albums and Tuner. Tuner's Windows app has copies of Issun's `WindowFit.cs`, `Announce.cs` and `Screenshot.cs`, kept in step by hand, and none of them has a fix that Issun's lacks. Build 222 has the fixes Tuner's notes left for Issun: Copy's clipboard options, MonoBlock's named font size, the comment on `LogTail.TrimSlack`, no `<Product>` line, and `build.yml` reading `<AssemblyName>`. Its log writer is a copy of Tuner's, and Tuner's took back the count of lost lines (Tuner's 58a250e, Dec 12, 2026, not pushed). Error lines can be selected and copied, as Albums' can, and since build 224 so can the "Couldn't start" card. Since build 225 the section headers are headings at level 2, as Tuner's are, and neither app's window has a page title (Tuner's db2521d, not pushed).
- Follow existing design standards, Dec 16, 2026: checked Dec 11, 2026. The look audit of Nov 27, 2026, compared every screen with Windows' own, and its eleven fixes are in build 214. Covers have a hairline in `ControlStrokeColorDefault`, the empty square has none, and the icons have no stroke of their own. On Dec 12, 2026, the owner asked whether the page title, the title bar's words again, is the standard on Windows. It isn't (design library, `audits/issun-2026-11-27/NOTES.md`, "Mistakes found"), and build 225 takes it out. Checked again on Dec 16, 2026, against the paragraph on a platform's framework as a language. The main window is built as Windows Settings builds a page, and since build 227 what's wrong is WinUI's InfoBar, kept in view until the status is resolved, as Microsoft's guidance for InfoBar has it. Setup follows Microsoft's wizard structure, and the Mac app on `mac-app` is laid out again as Mac apps lay out the same things. Left: what "Not yet seen" lists.
- App screenshots stay current, Dec 17, 2026: checked Dec 17, 2026. Issun's page on apps.kaydenpmd.net shows the Windows desktop of 2026.12.17.1-dev (a1ec20f) and the Mac window of 2026.12.17.2-dev (7930853), both showing Status without the check mark, and "The site's pictures" says how to take them again. The README has no pictures. A release that changes only the version needs none, as the rule's change of Dec 17, 2026, says. Checked again on Dec 17, 2026, against that day's second change, under which an app's page shows each platform the app runs on. Issun runs on Windows and the Mac, and its page shows both. Left: a Linux picture, once Issun has a Linux version (Queued work, item 5).
- Flags instead of values, Dec 7, 2026: checked Dec 11, 2026, in the XAML. Colors, type and corners come from theme resources, and since build 222 so does MonoBlock's font size, `CaptionTextBlockFontSize`, where it was 12. Other lines set a size as a number, such as the 1000 epx column and the 58 epx cover. Left: some of those numbers, such as the port box's 90, the Apply button's 88, the log box's 320 and the buttons' 64, have no comment saying where they came from and that WinUI has no resource for them. Each gets one, or a resource if WinUI has one, with the next change to its XAML, so no release goes out for comments alone. Build 222 changed `App.xaml` and `PairingCards.xaml`, and the numbers there, the Funnel reply box's margin and padding and the QR card's 64, 12 and 200, have no source in the commits that added them, so they wait for a measurement against Windows' own screens rather than a comment with a guessed source.
- Versions are dates, Dec 17, 2026: checked Dec 17, 2026. The version is the commit's date with the dev label on Windows and the Mac, and Issun has no build number. A day's later releases add their number after the date, such as 2026.12.17.1-dev, and the short commit ties a build to its commit in the tag, the files' names, the log and `/version`, never in the window, Settings › Apps or About Issun ("Telling builds apart").
- Artifacts look like iOS pages, Nov 26, 2026: checked Dec 11, 2026. Issun's two artifacts, Issun Setup Wording and Issun Setup Buttons, are built from the iOS page kit, whose `pages.json` lists both.
