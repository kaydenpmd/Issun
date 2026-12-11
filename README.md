# Issun

Issun shows what you're playing on Discord, as Rich Presence. It runs on a Windows PC beside the Discord desktop app. A source, such as an app on your phone, sends what's playing to Issun's address over HTTPS, and Issun passes it to Discord through the desktop app's own local connection.

## What it needs

- A 64-bit Windows PC with the Discord desktop app open. Issun is built for Windows 10 version 2004 and later and tested on Windows 11.
- Tailscale, signed in, with Funnel on. Funnel gives the PC an HTTPS address that a source can reach from anywhere. Setup can install Tailscale and turn on Funnel.

## Install

1. Download the `.exe` from the newest release on the [Releases](https://github.com/kaydenpmd/Issun/releases) page.
2. Open it. Issun isn't code-signed, so Windows SmartScreen warns the first time it runs. Select **More info**, and then select **Run anyway**.
3. Issun installs itself for your Windows account, adds a Start menu entry and opens setup.

Setup's Connect your relay page shows the endpoint and the key that a source needs, and a QR code that holds both.

Issun keeps running in the system tray after you close its window. To stop it, right-click its icon and select **Quit Issun**. To remove it, uninstall it from **Installed apps** in Windows Settings.
