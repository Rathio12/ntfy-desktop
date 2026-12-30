<p align="center"><img src="assets/ntfy-512.png" alt="ntfy logo" width="120"></p>
<h1 align="center">ntfy-desktop</h1>
<p align="center">Your <a href="https://ntfy.sh">ntfy</a> alerts on Windows and macOS. They stay on screen until you click them.</p>
<p align="center">
  <a href="https://github.com/Rathio12/ntfy-desktop/actions/workflows/release.yml"><img src="https://github.com/Rathio12/ntfy-desktop/actions/workflows/release.yml/badge.svg?branch=main" alt="release status"></a>
</p>

This is an **unofficial** client for the open source
[**ntfy**](https://github.com/binwiederhier/ntfy) project by Philipp C. Heckel.
It is not affiliated with or endorsed by ntfy.

![The app window on Windows](docs/screenshot.png)

| System | Status |
|--------|--------|
| Windows 10 (1809) or newer | Tested on Windows 11 |
| macOS 13 or newer | **Not tested on a Mac yet.** Built by CI only |

<p align="center"><img src="docs/popup.png" alt="An alert card with a camera picture and buttons" width="380"></p>

## Features

- Popups that stay until you click them, on the screen you choose; priority 5 opens a window in the
  middle with a 2 second alarm
- ntfy.sh and your own servers at the same time, with a username and password or an access token
- Action buttons and picture previews
- Send messages from the app
- Catches up on messages sent while the computer was off
- Forwards alerts to webhooks: Discord, Slack, Microsoft Teams or your own server
- Runs in the tray or menu bar, starts at login, updates itself on Windows
- Dark design

## Install

Download from the [latest release](https://github.com/Rathio12/ntfy-desktop/releases/latest).

**Windows:** download `ntfy-desktop-setup.exe` and run it. No .NET install is needed. The app is not
code-signed, so Windows may warn about it. Remove it under Settings, Apps.

**macOS:** needs an Apple Silicon Mac (M1 or newer). Unzip the download, move `ntfy-desktop.app` to
Applications and open it. It is not notarized, so allow it under System Settings,
Privacy & Security.

### Security warnings

The downloads are not signed with a paid certificate, so Windows SmartScreen
warns about them the first time. Choose **More info**, then **Run anyway**.
To check that a download was built by this repository from this source:

    gh attestation verify ntfy-desktop-windows-x64.zip --repo Rathio12/ntfy-desktop

Then type your topic name and press Add. Closing the window keeps the app running.

## Updates

On Windows the app looks for a new release when it starts and every few hours, and shows a card with
an **Update now** button when there is one. The installed app checks the
download against the SHA-256 GitHub publishes for it, waits until no alert is showing and the window is closed,
then restarts into the new version. Turn this off with **Update automatically**. The Mac app only
tells you that a new version is out.

## Priorities

| Priority | Popup | Sound |
|----------|-------|-------|
| 1 min | none, history only | none |
| 2 low | yes | none |
| 3 default | yes | notify sound |
| 4 high | red edge, goes ahead of lower ones | warning sound |
| 5 urgent | large window in the middle of the screen | 2 second alarm |

Right-click a popup to dismiss all. A switched-off topic is silent.

## Webhooks

Press **Webhooks…**, paste an address and choose the lowest priority to forward. A test alert is
sent at once and you are told whether it arrived. Discord, Slack and Teams get their own format;
Discord and Slack posts appear as **NTFY** with its logo;
other addresses get JSON with `title`, `message`, `topic`, `priority`, `tags`, `click` and `text`.

Alerts are forwarded only while this computer is awake, and two computers with the same webhook
each post it. Muted topics are not forwarded.

## Limits

- A computer that is asleep or off receives nothing until it wakes. ntfy.sh keeps messages
  for about 12 hours, so older ones are lost.
- The phone apps' "broadcast" actions are Android only and are not shown.
- Picture previews are limited to 5 MB PNG, JPEG and GIF files.

## Build

Needs the .NET 10 SDK.

    # Windows: runs the tests, then makes dist\ and the zip
    powershell -ExecutionPolicy Bypass -File scripts\build.ps1

    # macOS (run on a Mac)
    sh src/NtfyTray.Mac/build-app.sh

| Folder | Contents |
|--------|----------|
| `src/NtfyTray.Core` | Connection, alert rules and formatting, shared by both apps |
| `src/NtfyTray` | Windows app (Windows Forms) |
| `src/NtfyTray.Mac` | macOS app (Avalonia) |

See [CONTRIBUTING](CONTRIBUTING.md) and [SECURITY](SECURITY.md).

## Support the original project

Everything here rests on ntfy. If it is useful to you, please support its author:
[GitHub Sponsors](https://github.com/sponsors/binwiederhier),
[Liberapay](https://liberapay.com/ntfy) or an [ntfy Pro plan](https://ntfy.sh).

## Credits and license

[Apache License 2.0](LICENSE). The logo and emoji table come from
[ntfy](https://github.com/binwiederhier/ntfy); the emoji data originally from
[gemoji](https://github.com/github/gemoji). See [NOTICE](NOTICE).
