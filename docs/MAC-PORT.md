# macOS, Windows and iOS port log

Platform facts for the ports of the IS2L Dev Kit. One line per finished step, newest last.

## State

| Platform | State |
|---|---|
| macOS arm64 | builds, runs, packages as a signed `.app` and a `.dmg` (ad-hoc signature) |
| macOS x64 | not tried |
| Windows x64 | not tried on this branch |
| iOS | no head project yet |

## Log

- 2026-12-21: macOS arm64 (macOS 27.2, Xcode 27.2, .NET SDK 10.0.302). `./build.sh proof`: 160 of 160 checks.
  `./build.sh sleigh macos` with `MACOSX_DEPLOYMENT_TARGET=12.0` builds `libis2l_sleigh.dylib` (minimum macOS 12.0).
  `./build.sh desktop` publishes; the app opens, shows the Plug-ins page, and "+ Add plug-in" installs the
  hello-panel example, whose tab shows after a restart. New: `./build.sh mac-app` and `./build.sh mac-dmg`,
  `packaging/macos/`, `icon.icns` from `./build.sh icon`, and the app sets its own name for the macOS menu bar. The app
  copied out of the disk image passes `codesign --verify --deep --strict` and runs. Not verified: an Intel Mac,
  another Mac (Gatekeeper), Developer ID signing and notarization, the Decompiler panel loading a file in the packaged
  app.
