# Contributing

- Branch from `dev` and open the pull request against `dev`.
- `main` only receives what has passed the build on `dev`. Nothing is committed to it directly:
  when `dev` passes, the build opens a pull request and moves `main` forward to the tested commit.
- Put behaviour in `src/NtfyTray.Core` with a test, so Windows and macOS share it.
- macOS testers are very welcome: that app has not been run on a Mac yet.

For problems with ntfy itself, please go to the
[original project](https://github.com/binwiederhier/ntfy).
