# Platform status: macOS, Windows and iOS

This file is the source of the platform table for `README.md`. The release lead merges the table in; `README.md`
is not edited from here. Linux and Android are the release lead's and are not in this table.

State: 2026-12-24, product version 0.0.5-beta as the build reports it. Everything below was built or run at that
version or the same code one day earlier; nothing here was seen at a later version.

## How to read a cell

Each cell is one of three:

- **works**: seen on that platform, with the date and how it was seen:
  - *person*: somebody looked at it and used it;
  - *automated test, real input*: an automated test sent real keyboard, mouse or touch input inside a virtual machine or the
    simulator and read the screen back;
  - *window probe*: a probe inside the running, packaged app sent input into the toolkit's own input entry and had
    the toolkit render pictures. No key press or click went through the system's window server;
  - *command line*: the program's answer on the command line. Nobody looked at a window.
- **built, never run**: the build ends with exit code 0 and the result was never started on that platform.
- **missing**: it is not there, with the reason.

No cell rests on a person: the port log (`docs/MAC-PORT.md`) records no check by a person on any of these platforms.
The numbers in brackets point to the notes below the table, which say what exactly was seen and what was not.

## The table

| | macOS arm64 | macOS Intel | Windows x64 | Windows arm64 | iOS simulator | iOS device |
|---|---|---|---|---|---|---|
| The app starts | works: 2026-12-23, window probe and command line [1] | built, never run on an Intel Mac [2] | built, never run on an x64 PC [3] | works: 2026-12-23, automated test, real input in a VM [4] | works: 2026-12-22, the port log does not say how it was seen; a build of branch `mac-port-ios`: 2026-12-23, automated test, real input; on 2026-12-24 one start of that build drew nothing and a second try did not get as far as the app's own code [5] | built, never run [6] |
| A plug-in package installs and loads | works: 2026-12-23, command line and window probe [1] | built, never run on an Intel Mac [2] | built, never run on an x64 PC [3] | works: 2026-12-23, automated test, real input in a VM [4] | missing: a package is stored and its program code is not loaded, by design [7] | built, never run [6] [7] |
| Described panels with keyboard and pointer | works: 2026-12-23, window probe [8] | built, never run on an Intel Mac [2] | built, never run on an x64 PC [3] | works: 2026-12-23, automated test, real input in a VM [4] | works in a build of branch `mac-port-ios`: 2026-12-23, automated test, real input; no build made after that branch was merged here has run [9] | built, never run [6] |
| An add-on compiled into the app (iOS) | missing: no desktop package registers one [10] | missing [10] | missing [10] | missing [10] | works in a build of branch `mac-port-ios`: 2026-12-23, automated test, real input; no build made after that branch was merged here has run [9] | built, never run: a device build with the example compiled in was made on branch `mac-port-ios` before it was merged here [9] |
| The decompiler library | works: 2026-12-24, window probe; a test function with fewer than 15 bytes behind it in its segment was disassembled and not decompiled [11] | built, never run on an Intel Mac [11] | missing: no Windows build of the library was made [12] | missing: no Windows build of the library was made [12] | missing: the iOS project links none [13] | missing: the iOS project links none [13] |
| The package, its signature and how it is installed | works: 2026-12-23, command line: a `.dmg` with the app, ad-hoc signature; the app copied out of it starts [14] | built, never run on an Intel Mac: a `.dmg` with the app, ad-hoc signature [14] | built, never run on an x64 PC: a `.zip`, our program not signed [15] | works: 2026-12-23, automated test, real input in a VM, for the zip of the build before: unpacked, it started; the smaller zip that is built now was never started on Windows. A `.zip`, our program not signed [4] [15] | works: 2026-12-22, the port log does not say how it was seen: an `.app` with an ad-hoc signature that opened in a simulator; a build of branch `mac-port-ios` was installed and started there on 2026-12-23, automated test [16] | missing: the `.app` is not signed and no device installs it; no certificate and no profile exist [17] |

## Notes

1. macOS arm64, 2026-12-23: the app copied out of the disk image passes `codesign --verify --deep --strict` and
   stays up with a scratch home folder; `--add-plugin` and `--plugins-report` answer, and the report lists the
   described-panel example as installed and loaded. On 2026-12-24 the program in a freshly built bundle answered
   `--version` (the Intel one under Rosetta). On 2026-12-21 the port log records that the window opened, showed
   the Plug-ins page and that "+ Add plug-in" installed the hello-panel example, whose tab showed after a
   restart; it does not say how that was seen. Not seen: the app on a second Mac, where Gatekeeper judges a
   download, and anybody dragging the app from the disk image to Applications.
2. macOS Intel: the package is built on Apple Silicon and every program file in it holds x86_64 code. It never ran
   on an Intel Mac. Under Rosetta (Apple's translation of Intel code on an Apple chip), 2026-12-23, command line
   only: `--version`, `--plugins-report` and `--add-plugin` answered and the process stayed up for 20 seconds.
   Under Rosetta, 2026-12-24, window probe: in the Intel app on Apple Silicon every step passed in both panels of
   the described-panel example (236 steps with pointer, key and text events) and in the Decompiler panel (33
   steps: the two inputs of note 11, each decompiled to C that returns 0). The decompile error of note 11 came
   there too: with 0 and 14 zero bytes behind the seven code bytes the Decompile tab said
   `Error: error: unreadable`, and with 15 the function decompiled. That says how the Intel code behaves under
   translation, not on an Intel Mac. Nobody looked at its window.
3. Windows x64: cross-built on a Mac; it never ran on an x64 PC. Under the x64 emulation of a Windows 11 ARM64
   virtual machine, 2026-12-23, automated test, real input: the command-line answers were word for word those of the arm64
   package, the main window and the Plug-ins page drew, the described-panel example installed and loaded, and a
   value typed into an entry arrived when a button was pressed straight after (three times). The other kinds of
   the example were not tried there. As in note 4, the zip that ran was the build before the debug symbol files
   were left out; the zip as it is built now was not started on Windows. Emulation proves nothing about behaviour
   or speed on a real x64 PC.
4. Windows arm64, 2026-12-23, natively in a Windows 11 ARM64 virtual machine, automated test, real input: `--version`,
   `--plugins-report` and `--add-plugin` answered; the main window and the Plug-ins page drew; every kind the
   described-panel example shows was used with real mouse and keyboard events, including the file dialog and
   typing into an entry and pressing a button straight after (five times). The zip that ran was the build before
   the debug symbol files were left out and the licence files were added; the zip as it is built now was not
   started on Windows. On Windows the app always keeps its data in the user profile folder; it cannot be told to
   use another place.
5. iOS simulator (iPhone simulator, iOS 27.2): for this branch's code the port log records for 2026-12-22 that
   the app opened and showed the Plug-ins page, without saying how that was seen; nothing later was seen of this
   branch's build. On 2026-12-23 a build of branch `mac-port-ios`, which was merged into this branch on 2026-12-24,
   opened twice and was used with taps and the software keyboard. On 2026-12-24 one start of that build stayed on
   its launch picture: the app drew no first frame, and the simulator then stopped answering launch requests.
   Another app had been left running on that simulator. It is not known whether the app's start hung by itself or
   the simulator was already in a bad state; the cause was not found when this was written. A second try in the
   same night, after that simulator was restarted: the build was installed, the simulator's home-screen process
   took the request to open the app and never answered, and the app's own code did not run (no process and no log
   line of it), so that try says nothing about the app's start. A fault of the simulator is the likely cause and
   is not proven.
6. iOS device: `./build.sh ios` ends with exit code 0 and leaves an unsigned app. Nothing was ever installed or
   run on an iPhone or iPad.
7. On iOS the loader refuses program code from a plug-in file. Seen in the simulator on 2026-12-22: the
   desktop-only example package was stored and not loaded. A package without program code was not tried there.
8. macOS arm64, 2026-12-23, window probe inside the packaged app: every kind of the described-panel example
   answered, and a value typed into an entry arrived when a button was pressed straight after. Not covered: real
   key presses and clicks through the window server, the input method, the menu bar and the file dialog (the one
   button that opens it was not pressed). Seen there: the keyboard focus is lost when a pressed button disables
   itself.
9. Branch `mac-port-ios` was merged into this branch on 2026-12-24. Its entry point lets an app register an add-on
   whose code is compiled into it, the proof checks it (237 of 237 checks on 2026-12-24, 236 of 236 before the
   merge), and the simulator build compiles the described-panel example in: the simulator build of 2026-12-24
   holds the example, and no build made after the merge has run in a simulator (note 5). In the simulator,
   2026-12-23, automated test, real input, in a build of that branch before the merge: the Plug-ins page listed
   the example as built into the app, both panels opened, and every kind that could be reached was used with
   taps and the software keyboard, including typing and pressing a button straight after. Open for a decision:
   autocorrection in entries, the keyboard's Done bar taking taps, a tall entry ending under that bar. A device
   build with the example compiled in ended with exit code 0 on that branch and was never run; the default
   device build leaves the example out, as the device build of 2026-12-24 showed.
10. The desktop apps load add-ons from plug-in packages; none registers an add-on compiled into it.
11. macOS: `./build.sh sleigh osx-arm64` and `./build.sh sleigh osx-x64` build the library and the package holds
    it. On 2026-12-23 the libraries inside the two bundles were loaded by a Python script outside the app on Apple
    Silicon (an x86_64 Python under Rosetta for the Intel one), and both answered their version call with
    `api_version 1`. On 2026-12-24 the window probe opened the Decompiler panel in the arm64 app taken out of the
    disk image, typed a path into its entry and pressed Enter, for two inputs: a 191-byte ELF64 x86-64 test file
    written for the check (seven code bytes and 64 zero bytes behind them) and the system program `/usr/bin/true`
    (a universal Mach-O, shown as arm64). For both the panel named the format, listed the functions, showed the
    disassembly and decompiled the entry function to C that returns 0. The same seven code bytes with fewer than
    15 bytes behind them in their segment were disassembled and not decompiled: with 0, 1, 8, 9, 12, 13 and 14
    zero bytes behind them the Decompile tab said `Error: error: unreadable`, and with 15, 16 and 64 the function
    decompiled. It also decompiled when the segment was 64 bytes longer in memory than in the file. Not seen: the
    buttons that open a file dialog, notes, renames, byte patches, the search, PE, DEX and APK files, and
    anything on an Intel Mac (for the Intel app under Rosetta see note 2).
12. Windows: the zips hold no `is2l_sleigh.dll`, and `tools/release.sh` says so in its result. The library needs
    a build of `native/sleigh` with a Windows C++ compiler and zlib for Windows; none was made on the Mac side.
    The Decompiler panel says the library is missing.
13. iOS: `src/iOS/iOS.csproj` names no decompiler library, so the app holds none. `./build.sh sleigh ios` and
    `sleigh ios-sim` are there to build a static library; they were not run for this table.
14. macOS: `tools/release.sh macos-arm64` and `tools/release.sh macos-x64` make
    `artifacts/platforms/is2l-dev-kit-<version>-osx-<arch>.dmg`. The app in it is signed ad hoc with the hardened
    runtime and the entitlements in `packaging/macos/entitlements.plist`; the disk image itself is not signed and
    nothing is notarized. An ad-hoc signature is good for the Mac that built it. What a public download needs is in
    `docs/SIGNING.md`.
15. Windows: `tools/release.sh windows-x64` and `tools/release.sh windows-arm64` make
    `artifacts/platforms/is2l-dev-kit-<version>-win-<arch>.zip` on a Mac. The Kit's own program and libraries in
    it are not signed (`tools/release.sh` reads this for `is2l-dev-kit.exe`). A scan of the win-x64 zip on
    2026-12-24 found 223 program files: 192 carry a signature block, the libraries of the .NET runtime among
    them, and 31 carry none. The 31 are the Kit's four and 27 libraries of other makers: 23 Avalonia libraries,
    MicroCom.Runtime, SharpCompress, Tmds.DBus.Protocol and ZstdSharp. The win-arm64 zip gave the same 31 names
    (223 program files, 192 with a signature block). Whose signatures the others carry and whether they are valid
    was not checked. In the virtual machine the copies carried no download mark, so Windows was never asked to
    judge an unsigned download.
16. iOS simulator: `./build.sh ios-sim` makes `artifacts/ios-sim/Is2l.DevKit.app` (Debug, arm64) with an ad-hoc
    signature. The build that was installed into an iPhone simulator and started there on 2026-12-23 was one of
    branch `mac-port-ios`, made with the same command. For this branch's own build the port log records for
    2026-12-22 that the app opened in the simulator, without saying how that was seen. It is not a release
    package.
17. iOS device: `tools/release.sh ios` makes the unsigned `artifacts/ios/Is2l.DevKit.app` and zips it as
    `artifacts/platforms/is2l-dev-kit-<version>-ios-arm64-unsigned.zip`. There is no `.ipa`, no certificate and no
    provisioning profile; `docs/SIGNING.md` says what is needed.
