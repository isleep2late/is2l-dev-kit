# macOS, Windows and iOS port log

Platform facts for the ports of the IS2L Dev Kit. One line per finished step, newest last.

## State

| Platform | State |
|---|---|
| macOS arm64 | builds, runs, packages as a signed `.app` and a `.dmg` (ad-hoc signature) |
| macOS x64 | not tried |
| Windows x64 | cross-built and zipped on a Mac (`desktop win-x64`, `win-zip`); not started on Windows |
| iOS | head project `src/iOS`; runs in the iPhone simulator; compiles, unsigned, for devices; not run on a device |

## Log

- 2026-12-21: macOS arm64 (macOS 27.2, Xcode 27.2, .NET SDK 10.0.302). `./build.sh proof`: 160 of 160 checks.
  `./build.sh sleigh macos` with `MACOSX_DEPLOYMENT_TARGET=12.0` builds `libis2l_sleigh.dylib` (minimum macOS 12.0).
  `./build.sh desktop` publishes; the app opens, shows the Plug-ins page, and "+ Add plug-in" installs the
  hello-panel example, whose tab shows after a restart. New: `./build.sh mac-app` and `./build.sh mac-dmg`,
  `packaging/macos/`, `icon.icns` from `./build.sh icon`, and the app sets its own name for the macOS menu bar. The app
  copied out of the disk image passes `codesign --verify --deep --strict` and runs. Not verified: an Intel Mac,
  another Mac (Gatekeeper), Developer ID signing and notarization, the Decompiler panel loading a file in the packaged
  app.
- 2026-12-22: iOS head added in `src/iOS` (.NET iOS pack 26.5, Xcode 26.6): `./build.sh ios-sim` (Debug, interpreter, no trimming) and `./build.sh ios` (Release `ios-arm64`, unsigned, ahead-of-time compiled, framework trimmed) both compile. In the iPhone simulator (iOS 27.2) the app opens, shows the Plug-ins page and stores the desktop-only example plug-in without loading it. The loader refuses program code from a plug-in file on the iOS head. Not run on a device.
- 2026-12-22: Windows package from a Mac: `./build.sh desktop win-x64` then `./build.sh win-zip` (new) make `artifacts/platforms/is2l-dev-kit-0.0.5-beta-win-x64.zip`. Cross-built on Apple Silicon; not started on Windows. No decompiler library in it (that needs a Windows or MinGW build of `native/sleigh`), not signed.
