## 1.1.0

- A real Windows installer, `ntfy-desktop-setup.exe`, with the license shown during setup
- Your own ntfy servers, with a username and password or an access token for each, and topics from
  several servers at once
- On Windows, settings and history are now kept in `%APPDATA%\ntfy`; existing ones move over
- Windows updates are now verified with the SHA-256 GitHub publishes for each download, so
  releases no longer include `SHA256SUMS.txt`
- **If you installed 1.0.0, install 1.1.0 by hand once.** 1.0.0 cannot update itself to it.

**Windows:** download and run `ntfy-desktop-setup.exe`. The zip is what the app updates itself from. The app is not code-signed, so Windows may warn you.

**macOS:** Apple Silicon (M1 or newer) only. Built by CI and **not yet tested on a Mac**. Unzip,
move the app to Applications, and on first launch allow it under System Settings, Privacy & Security.

## 1.0.0

First release of ntfy-desktop, an unofficial desktop client for
[ntfy](https://github.com/binwiederhier/ntfy).

- Runs in the tray (Windows) or menu bar (macOS) and can start at login
- Popups that stay until clicked, on the screen you choose
- Priorities 1 to 5; priority 5 opens a window in the middle of the screen with a 2 second alarm
- Catches up on messages sent while the computer was off
- Forwards alerts to Discord, Slack, Microsoft Teams or any webhook, with a test button
- Updates itself from GitHub releases on Windows; the Mac app tells you about new versions
- Dark design

**Windows:** unzip and run `Install.cmd`. The app is not code-signed, so Windows may warn you.

**macOS:** Apple Silicon (M1 or newer) only. Built by CI and **not yet tested on a Mac**. Unzip, move the app to Applications,
and on first launch allow it under System Settings, Privacy & Security.
