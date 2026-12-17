# Issun

Issun shows what you're playing on Discord, as Rich Presence. It runs on a Windows PC or a Mac beside the Discord desktop app. A source, such as an app on your phone, sends what's playing to Issun's address over HTTPS, and Issun passes it to Discord through the desktop app's own local connection.

## What it needs

- The Discord desktop app, open.
- A 64-bit Windows PC or a Mac. Issun for Windows is built for Windows 10 version 2004 and later and tested on Windows 11. Issun for the Mac is built for macOS 15 and later, on Apple silicon or Intel.
- Tailscale, signed in, with Funnel on. Funnel gives the computer an HTTPS address that a source can reach from anywhere. Setup can turn on Funnel, and on Windows it can install Tailscale too.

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

## Connect a source

Setup's Connect your relay step shows the endpoint and the key that a source needs, and a QR code that holds both. Issun's window on Windows and its settings on the Mac show them too.
