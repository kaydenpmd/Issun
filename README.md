# Issun

Issun shows what you're playing on Discord, as Rich Presence. It runs on a Windows PC, a Mac or a Linux PC beside the Discord desktop app. A source, such as an app on your phone, sends what's playing to Issun's address over HTTPS, and Issun passes it to Discord through the desktop app's own local connection.

## What it needs

- The Discord desktop app, open.
- A 64-bit Windows PC, a Mac or a Linux PC. Issun for Windows is built for Windows 10 version 2004 and later and tested on Windows 11. Issun for the Mac is built for macOS 15 and later, on Apple silicon or Intel. Issun for Linux is a Flatpak for x86_64 and ARM64 PCs, tested on GNOME 51 and KDE Plasma 6.8.
- Tailscale, signed in, with Funnel on. Funnel gives the computer an HTTPS address that a source can reach from anywhere. Setup can turn on Funnel, and on Windows it can install Tailscale too. On Linux, Tailscale lets Issun turn on Funnel only after you run `sudo tailscale set --operator=$USER` once in a terminal, and Issun shows that command when it's needed.

## Install on Windows

1. Download the `.exe` from the newest release on the [Releases](https://github.com/kaydenpmd/Issun/releases) page.
2. Open it. Issun isn't code-signed, so Windows SmartScreen warns the first time it runs. Select **More info**, and then select **Run anyway**.
3. Issun installs itself for your Windows account, adds a Start menu entry and opens setup.

Issun keeps running in the system tray after you close its window. To stop it, right-click its icon and select **Quit Issun**. To remove it, uninstall it from **Installed apps** in Windows Settings.

## Install on a Mac

1. Download the `.zip` whose name ends in `-mac` from the newest release on the [Releases](https://github.com/kaydenpmd/Issun/releases) page.
2. Open the `.zip`, and move Issun to your Applications folder.
3. Open Issun. Apple hasn't notarized it, so macOS won't open it the first time. Choose System Settings from the Apple menu, click **Privacy & Security**, and click **Open Anyway** beside the message about Issun.
4. Issun opens setup, and its icon appears in the menu bar.

Issun keeps running in the menu bar after you close its windows. To stop it, click its icon and choose **Quit Issun**. To remove it, quit it and move it from Applications to the Trash.

## Install on Linux

If your PC doesn't have Flatpak yet, set it up first with the steps on [flathub.org/setup](https://flathub.org/setup).

1. Download `Issun.flatpakref` from the newest release on the [Releases](https://github.com/kaydenpmd/Issun/releases) page. It's the same file for x86_64 and ARM64 PCs.
2. Open it in GNOME Software or Discover, or run `flatpak install --user Issun.flatpakref` in the folder you downloaded it to. Flatpak installs Issun for your PC's processor. If your PC doesn't have KDE's Flatpak runtime 6.11 yet, Flatpak downloads it from Flathub too.
3. Open Issun from your apps. It opens setup.

Issun gets its updates from its own Flatpak repository, as your other Flatpak apps get theirs. It keeps running after you close its window. To stop it on GNOME, press Ctrl+Q in its window, or click its close button under Background Apps in the system menu. On KDE Plasma, choose **Quit** from the main menu in its window's toolbar, or press Ctrl+Q. To remove it, remove it in GNOME Software or Discover, or run `flatpak uninstall io.github.kaydenpmd.Issun`.

## Log sharing

On Windows and on a Mac, Issun asks during setup whether it can share its log with the developer, who uses it to find and fix problems. The log says what Issun did, when, and what went wrong, with the versions of Issun and of Windows or macOS, the offset from UTC, and a random number that stands for your copy of Issun. Issun takes out names, songs, IP addresses, links, and file locations before it sends the log. To change your answer on Windows, use **Diagnostic data** under About in Issun's window. On a Mac, use **Share App Analytics** in the General pane of Issun's settings.

## Connect a source

Setup's Connect your relay step shows the endpoint and the key that a source needs, and a QR code that holds both. Issun's window on Windows and on Linux and its settings on the Mac show them too. Issun tells a source that has the key your computer's name, as your computer's settings show it.

## License

Copyright (C) 2026 kaydenpmd. Issun is licensed under [GPL-3.0](LICENSE).
