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
- **built, never run**: the build ends with exit code 0 and the result was never started on that platform. A
  Windows x64 cell that adds "under ARM emulation only" means that the same files ran on an ARM64 machine that
  translates x64 code; that is not a run on the platform, and the note says what was seen.
- **missing**: it is not there, with the reason.

No cell rests on a person: the port log (`docs/MAC-PORT.md`) records no check by a person on any of these platforms.
The numbers in brackets point to the notes below the table, which say what exactly was seen and what was not.

## The table

| | macOS arm64 | macOS Intel | Windows x64 | Windows arm64 | iOS simulator | iOS device |
|---|---|---|---|---|---|---|
| The app starts | works: 2026-12-23, window probe and command line [1] | built, never run on an Intel Mac [2] | built, never run on an x64 PC; started under ARM emulation only: 2026-12-24 [3] | works: 2026-12-24, automated test, real input in a VM [4] | works: 2026-12-24, automated test, real input: a build of this branch was started three times [5] | built, never run [6] |
| A plug-in package installs and loads | works: 2026-12-23, command line and window probe [1] | built, never run on an Intel Mac [2] | built, never run on an x64 PC; installed and loaded under ARM emulation only: 2026-12-24 [3] | works: 2026-12-24, command line and automated test, real input in a VM [4] | missing: a package is stored and its program code is not loaded, by design [7] | built, never run [6] [7] |
| Described panels with keyboard and pointer | works: 2026-12-23, window probe [8] | built, never run on an Intel Mac [2] | built, never run on an x64 PC; a short round under ARM emulation only: 2026-12-24 [3] | works: 2026-12-24, automated test, real input in a VM; a file chosen in the file dialog was not seen that day [4] | works: 2026-12-24, automated test, real input, in a build of this branch: taps and the software keyboard; a file chosen in the file picker was not seen [9] | built, never run [6] |
| An add-on compiled into the app (iOS) | missing: no desktop package registers one [10] | missing [10] | missing [10] | missing [10] | works: 2026-12-24, automated test, real input, in a build of this branch: listed as built into the app, hidden and shown again over restarts of the app [9] | built, never run: a device build with the example compiled in was made on branch `mac-port-ios` before it was merged here [9] |
| The decompiler library | works: 2026-12-24, window probe; a test function with fewer than 15 bytes behind it in its segment was disassembled and not decompiled [11] | built, never run on an Intel Mac [11] | missing: the zip carries none; no Windows build of the library was made [12] | missing: the zip carries none; no Windows build of the library was made [12] | missing: the iOS project links none [13] | missing: the iOS project links none [13] |
| The package, its signature and how it is installed | works: 2026-12-23, command line: a `.dmg` with the app, ad-hoc signature; the app copied out of it starts [14] | built, never run on an Intel Mac: a `.dmg` with the app, ad-hoc signature [14] | built, never run on an x64 PC; the zip that `tools/release.sh` builds, unpacked, started under ARM emulation only: 2026-12-24. A `.zip`, our program not signed [3] [15] | works: 2026-12-24, automated test, real input in a VM: the zip that `tools/release.sh` builds, unpacked, started. A `.zip`, our program not signed [4] [15] | works: 2026-12-24, automated test: the `.app` that `./build.sh ios-sim` makes at this branch, ad-hoc signature, was installed into an iPhone simulator and started there [16] | missing: the `.app` is not signed and no device installs it; no certificate and no profile exist [17] |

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
3. Windows x64: cross-built on a Mac; it never ran on an x64 PC. All that was seen of it ran under the x64
   emulation of a Windows 11 ARM64 virtual machine, and emulation proves nothing about behaviour or speed on a
   real x64 PC. There, 2026-12-24, automated test, real input: the zip that `tools/release.sh windows-x64` builds
   was unpacked and started. `--version`, `--plugins-report` and `--add-plugin` answered with exit code 0, and
   the report listed the described-panel example as installed and loaded; the main window drew with the
   example's two panels among its tabs, and the Plug-ins window listed the example as installed; a value typed
   into an entry arrived when a button was pressed straight after (three times); in the example's first panel a
   typed note was taken with Enter and the switch answered. Not tried there: the other kinds of the example, the
   pickers, the table and the file dialog. Zips built with the window fix of note 4 were started there too, and
   their main window and Plug-ins window opened inside the working area of the screen. On 2026-12-23 the zip of
   the build before (with the debug symbol files, without the licence files) had passed a round of the same
   kind there.
4. Windows arm64, natively in a Windows 11 ARM64 virtual machine, automated test, real input (mouse and keyboard
   events sent at screen positions; the controls were found and their texts read back through the system's
   automation interface). On 2026-12-24 the zip that `tools/release.sh windows-arm64` builds was unpacked and
   started: `--version`, `--plugins-report` and `--add-plugin` answered with exit code 0, and the report listed
   the described-panel example as installed and loaded; the main window drew with the example's two panels
   among its tabs, and the Plug-ins window listed the example as installed and not signed. In both panels every
   kind they show was used, with two exceptions: the button that opens the file dialog opened it and the dialog
   was closed again without a file, so a chosen file arriving in the panel was not seen that day (it was seen on
   2026-12-23 with the zip of the build before, which held the debug symbol files and no licence files); and
   that text can be selected was judged from a picture only. What an entry held arrived whole when a button was
   pressed straight after: six of six times, and six of six again in a second, independent run, in which one
   entry had kept only the first 24 of 54 typed letters, its own limit. Seen
   once in ten tries in that second run and not explained: the keys for "select all" before typing did not
   replace the old text of an entry; it is not known whether the app or the virtual machine's generated input
   lost them.
   The window fix: on that screen (a working area of 1382 by 819 units at a scale of 250 %) the main window
   opened with its lower edge below the screen and the Plug-ins window with its title bar above it, on
   2026-12-23 and again on 2026-12-24. Since then, on Windows, a window that opens larger than the working area
   of its screen, or partly outside it, is made to fit and moved inside (`EditorUi.KeepOnScreen`; Linux and
   macOS are unchanged). Seen with the fix, natively: both windows opened inside the working area, and a second
   window that would have opened mostly outside, because the main window had been moved mostly off the screen,
   opened inside. Not seen: a second screen, another scale factor, a screen on which the windows fit by
   themselves.
   The zips that ran were built at commits `aaaa120` (before the fix), `b082817` and `5a6d92c` (with it), and
   one from the source of `b082817` before it was committed, on which the last third of the kinds was used. The
   later commits this table knows of changed documents only; a zip built from them was not started on Windows.
   On Windows the app always keeps its data in the user profile folder; it cannot be told to use another place.
5. iOS simulator (iPhone simulator, iOS 27.2), 2026-12-24, automated test, real input (taps sent to the
   simulator, the screen read back as text and in pictures): the app that `./build.sh ios-sim` made at this
   branch was installed and started. The home page drew with the five built-in panels and the two panels of the
   described-panel example, and the app was stopped and started again twice in that run; every start drew the
   home page. Before that: the port log records for 2026-12-22 that the app opened and showed the Plug-ins page,
   without saying how that was seen, and on 2026-12-23 a build of branch `mac-port-ios`, which was merged into
   this branch on 2026-12-24, opened twice. In the night before the run of 2026-12-24 one start of that build
   stayed on its launch picture and the simulator then stopped answering launch requests; a second try, after
   that simulator was restarted, did not get as far as the app's own code (no process and no log line of it).
   All simulators were shut down and started again before the run of 2026-12-24, and no start failed in it.
   That fits a fault of the simulators in that night and does not prove it: the failing state was not looked at
   again.
6. iOS device: `./build.sh ios` ends with exit code 0 and leaves an unsigned app. Nothing was ever installed or
   run on an iPhone or iPad.
7. On iOS the loader refuses program code from a plug-in file. Seen in the simulator on 2026-12-22: the
   desktop-only example package was stored and not loaded. On 2026-12-24 that stored package was still listed on
   the Plug-ins page as installed and not for this device, and the home page offered no panel of it. A package
   without program code was not tried there.
8. macOS arm64, 2026-12-23, window probe inside the packaged app: every kind of the described-panel example
   answered, and a value typed into an entry arrived when a button was pressed straight after. Not covered: real
   key presses and clicks through the window server, the input method, the menu bar and the file dialog (the one
   button that opens it was not pressed). Seen there: the keyboard focus is lost when a pressed button disables
   itself.
9. Branch `mac-port-ios` was merged into this branch on 2026-12-24. Its entry point lets an app register an add-on
   whose code is compiled into it, the proof checks it (237 of 237 checks on 2026-12-24, 236 of 236 before the
   merge), and the simulator build compiles the described-panel example in. In the simulator, 2026-12-24,
   automated test, real input, in a build of this branch (note 5): the Plug-ins page listed the example under the
   bundled add-ons as built into the app, with the line that it can be hidden and not removed, and both panels
   opened. Every letter and digit was typed by tapping the keys of the software keyboard. What an entry held
   arrived when a button was pressed straight after, five of five times in the second panel: the name entry
   twice, the number entry with its step button, the entry that tells while typing with the late answer ticked,
   and the entry inside the group, where the panel's own log showed the entry's text before the press. In the
   first panel a note was typed and the count button pressed straight after, in two runs that day, and the note
   was taken both times. In the first run it was not seen whether that press also ran the count (the count was
   seen running after a later press); in the second a picture taken shortly after the press showed the bar partly
   filled and the count button dimmed, so that press ran the count too. The gap between the last key and the
   press was one step of the test tool and was not measured. Also used that day: in the first panel
   the switch, the plain picker (a wheel), an entry committed with Return, the failing act, the fold and the
   button that is disabled without notes; in the second panel the hex entry, the address entry, a check, the
   picker with search (by a tap on a line, without typing into its search), the picker that fills when it opens,
   the picker whose choices change, the group that disables its controls, a tap on a table row, the entry with
   several lines and one of the two scroll-to buttons. The button that asks for a file opened the system's file
   picker on an empty folder, and the picker was closed again: a chosen file arriving in the panel was not seen.
   Not used that day: the other scroll-to button, the step-down button, the check that makes the list follow its
   end, selecting text, the Favourite button, rotation with panes side by side, and an iPad. Hiding, seen the
   same day: with the example's switch off the page said that it is hidden; after the app was stopped and
   started, its two panels were gone from the home page and its row was still listed, with the switch off;
   switched on again, the page said that it is shown, the panels did not come back in that session and nothing
   said that a restart is needed; after one more restart they were back. On 2026-12-23 a build of branch
   `mac-port-ios` before the merge had passed a round of the same kind. Open for a decision since then:
   autocorrection in entries (on 2026-12-24 the first run typed words the keyboard keeps; in the second run
   letters that make no word arrived uncorrected when a button was pressed straight after, and a non-word followed
   by a space or by Return was not tried), the keyboard's Done bar taking taps, a tall entry ending under that
   bar. A device build with the example compiled
   in ended with exit code 0 on branch `mac-port-ios` and was never run; the default device build leaves the
   example out, as the device build of 2026-12-24 showed.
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
    a build of `native/sleigh` with a Windows C++ compiler and zlib for Windows; none was made on the Mac side:
    the cross compiler for Windows x64 on the Mac that builds the zips comes without zlib, and that Mac has no
    cross compiler for Windows on ARM64. The program is written to say in the Decompiler panel that the library
    is missing; no run recorded for this table opened that panel on Windows, so nothing of the decompiler was
    seen there.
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
    was not checked. On 2026-12-24 both zips were copied into the virtual machine of notes 3 and 4, where their
    sha256 was the Mac's, and unpacked to 268 files each; what ran is in those notes. In the virtual machine the
    copies carried no download mark, so Windows was never asked to judge an unsigned download.
16. iOS simulator: `./build.sh ios-sim` makes `artifacts/ios-sim/Is2l.DevKit.app` (Debug, arm64) with an ad-hoc
    signature. On 2026-12-24 the app made with that command at this branch was installed into an iPhone
    simulator with `xcrun simctl install` and started there (note 5). It is not a release package.
17. iOS device: `tools/release.sh ios` makes the unsigned `artifacts/ios/Is2l.DevKit.app` and zips it as
    `artifacts/platforms/is2l-dev-kit-<version>-ios-arm64-unsigned.zip`. There is no `.ipa`, no certificate and no
    provisioning profile; `docs/SIGNING.md` says what is needed.
