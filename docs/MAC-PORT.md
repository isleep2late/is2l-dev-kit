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
- 2026-12-23: at main 01394fc on macOS arm64: `./build.sh proof` 236 of 236, the four examples pack, the decompiler library, `desktop`, `mac-app` and `mac-dmg` build, signatures verify, the app from the disk image stays up with a scratch HOME, and `--add-plugin` and `--plugins-report` install and load the described-panel example. Packaging changes on this branch: the Windows zips and the macOS bundle leave out `*.pdb` (no file names the build folder any more) and carry `LICENSE` and `THIRD_PARTY_NOTICES.md`; the desktop publish takes the decompiler library from a folder of its own platform first; the bundle script stops when a file holds no code for the bundle's architecture; `mac-dmg` falls back to `diskutil image create`. Sizes: win-x64 zip 51,587,528 bytes, win-arm64 zip 49,533,882, arm64 disk image 55,631,609, Intel disk image 57,774,553. An independent check confirmed these and found smaller open points: the architecture checks read only a library's label, a stale per-platform library folder wins silently, Windows libraries get no architecture check.
- 2026-12-23: Intel Mac package (`desktop osx-x64`, `mac-app osx-x64`, `mac-dmg osx-x64`): builds, every Mach-O is x86_64, and under Rosetta on an Apple chip the app answers `--version`, `--plugins-report` and `--add-plugin` and stays up for 20 seconds. Not run on an Intel Mac; nobody looked at its window. Recommendation: two Mac packages, not a universal bundle.
- 2026-12-23: the Windows packages were started in a Windows 11 ARM64 virtual machine. The win-arm64 zip runs natively: `--version`, `--plugins-report` and `--add-plugin` answer, the window draws, and every kind of the described-panel example was used with real keyboard and mouse input, including typing into an entry and pressing a button straight after. The win-x64 zip passed a shorter round under ARM emulation, which is no proof for a real x64 PC. On Windows the app cannot be told to keep its data folder elsewhere: it always uses the user profile folder.
- 2026-12-23: a described panel was driven inside the packaged macOS app by a startup-hook probe (input sent into the toolkit's own input entry, pictures rendered by the toolkit): every kind of the example worked, and a value typed into an entry arrived when a button was pressed straight after. Not covered: real key presses and clicks through the window server, the input method, the menu bar, the file dialog. Seen there: the keyboard focus is lost when a pressed button disables itself.
- 2026-12-23: the owner confirmed the bundle identifier `com.isleep2late.devkit.desktop` for the macOS app ("yes that bundle id is right").
- 2026-12-23: branch `mac-port-ios`, not merged here yet because its independent check is not finished: an entry point for add-ons whose code is compiled into the app (`PluginCompiledIn.Add`), proof check I3 (237 of 237), the described-panel example compiled into the simulator build, and a run in the iPhone simulator where every kind worked with the software keyboard. Open for a decision: autocorrection in entries, the keyboard's Done bar taking taps, a tall entry ending under that bar.
