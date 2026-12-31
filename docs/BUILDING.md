# Building and running

## What you need

| Tool | Used for |
|---|---|
| .NET SDK 10.0.302, or a later 10.0 feature band (`global.json` rolls forward to the latest feature band) | every build |
| `bash` | `build.sh` |
| `python3` (standard library only) | `./build.sh plugin-pack`, `./build.sh example`, `./build.sh proof`, `./build.sh icon` |
| the `openssl` command | only for `plugin-pack --sign` and `plugin-pack --trust-line` |
| a C++17 compiler (`g++` or `clang++`) and zlib | only for `./build.sh sleigh`, the Dev Kit Decompiler library |

The first build restores NuGet packages: `Avalonia`, `Avalonia.Desktop`, `Avalonia.Themes.Fluent` and
`Avalonia.Fonts.Inter` 12.1.6 and what they depend on (listed in `THIRD_PARTY_NOTICES.md`), `SharpCompress` 0.50.8 and
`ZstdSharp.Port` 0.8.8 (xz and zstd members of `.deb` packages), plus the .NET runtime pack for the system you publish
for. The Android and iOS builds restore `Microsoft.Maui.Controls` 10.0.100 instead.

## The build script

`./build.sh` with no argument prints what it can do:

| Command | What it does |
|---|---|
| `./build.sh desktop [<rid>]` | publishes the desktop frame, self-contained, to `artifacts/desktop/<rid>`. Without `<rid>` it picks this machine's: `linux-x64`, `linux-arm64`, `osx-x64`, `osx-arm64`, `win-x64` or `win-arm64` |
| `./build.sh proof` | builds `tools/FrameProof`, packs the example and runs the frame's checks against it; exit code 0 only when every check holds |
| `./build.sh example` | builds `plugins/examples/hello-panel` and packs it to `artifacts/plugins/example.hello-panel-1.0.0.is2lplug`; also packs `plugins/examples/hello-scripts` to `artifacts/plugins/example.hello-scripts-1.0.0.is2lplug`, and builds and packs the `host-probe` and `described-panel` examples |
| `./build.sh plugin-pack <folder> [<out.is2lplug>] [--sign <p256 key.pem>]` | makes a package from a folder that holds a `plugin.json` |
| `./build.sh plugin-pack --trust-line <p256 key.pem> <name>` | prints the public key line for `trusted-keys.txt` |
| `./build.sh icon` | redraws `src/Desktop/Assets/icon.png`, `icon.ico` and `icon.icns` with `tools/icon/make_icon.py` |
| `./build.sh win-zip [<rid>]` | after `desktop <rid>`: zips `artifacts/desktop/<rid>` (default `win-x64`) to `artifacts/platforms/is2l-dev-kit-<version>-<rid>.zip`; unsigned. The debug symbol files (`*.pdb`) stay out of the zip, and `LICENSE` and `THIRD_PARTY_NOTICES.md` go in beside the program |
| `./build.sh mac-app [<rid>]` | on a Mac, after `desktop`: makes and signs `artifacts/platforms/<rid>/IS2L Dev Kit.app`; see macOS below |
| `./build.sh mac-dmg [<rid>]` | on a Mac, after `mac-app`: makes `artifacts/platforms/is2l-dev-kit-<version>-<rid>.dmg` |
| `./build.sh clean` | deletes `artifacts` and every `bin` and `obj` folder |
| `./build.sh ios-sim` | on a Mac: builds the iOS frame for the simulator to `artifacts/ios-sim/Is2l.DevKit.app`; see iOS below |
| `./build.sh ios` | on a Mac: compiles the iOS frame for devices, unsigned, to `artifacts/ios/Is2l.DevKit.app` |
| `./build.sh android` | builds the Android frame to `artifacts/android/is2l-dev-kit.apk`; see Android below |

## Release packages for macOS, Windows and iOS

`tools/release.sh <platform>` builds the release package of one platform from this checkout: `./build.sh proof` first,
then the `./build.sh` targets of that platform in order. It stops at the first step that fails, checks the package
and prints its version, size and sha256. The version is read from the build.

| Command | Steps after the proof | Package in `artifacts/platforms` |
|---|---|---|
| `tools/release.sh macos-arm64` | `sleigh`, `desktop`, `mac-app` and `mac-dmg`, each with `osx-arm64` | `is2l-dev-kit-<version>-osx-arm64.dmg` |
| `tools/release.sh macos-x64` | the same with `osx-x64` | `is2l-dev-kit-<version>-osx-x64.dmg` |
| `tools/release.sh windows-x64` | `desktop win-x64`, `win-zip win-x64` | `is2l-dev-kit-<version>-win-x64.zip` |
| `tools/release.sh windows-arm64` | the same with `win-arm64` | `is2l-dev-kit-<version>-win-arm64.zip` |
| `tools/release.sh ios` | `ios`, after `src/iOS/obj` is removed; the app is zipped as it is | `is2l-dev-kit-<version>-ios-arm64-unsigned.zip` |
| `tools/release.sh all` | the proof once, then every platform above in this order | all five |

The macOS and iOS packages are made on a Mac. The Windows zips need only the .NET SDK and `python3`; they were built
on a Mac, and this guide knows of no build of them on another system. `IS2L_RELEASE_NEED_DECOMPILER=1` makes a
Windows package without the decompiler library a failure. The script signs nothing itself; `docs/SIGNING.md` says what a release signature needs. A run that stops, at a failing step or check or
by a signal, renames the package it had written by then to `<name>.rejected`. With `all`, the first platform that
fails ends the run: the lines of the platforms that passed before it stay in the output, and the closing `result`
lines are not printed.

On 2026-12-24 each of the five platforms was built with its own command on an Apple Silicon Mac and ended with exit
code 0. The same day `tools/release.sh all` built the five packages there in one run and ended with exit code 0. It
ran in a checkout in which earlier builds had left their object folders, and the script removes only the iOS one, so
it was not a build from a fresh clone. What was seen of the packages is in `docs/PLATFORM-STATUS.md`.

## Linux

```bash
./build.sh desktop
artifacts/desktop/linux-x64/is2l-dev-kit
```

0.0.5-beta was built on `linux-x64`. It was published with `./build.sh desktop` and run on a virtual X display
(Xvfb) with an empty home folder: it opened straight into the frame, took the two examples from the command line
into the running window, and the Dev Kit Decompiler decompiled a system program. The window needs an X display. It has not been looked at on
a physical screen, under Wayland without XWayland, or on `linux-arm64`.

The published folder is self-contained (it carries the .NET runtime), so the machine that runs it needs no .NET
installed. There is no installer, no desktop entry and no file association in this repository: to open a
`.is2lplug` from a file manager you would register `application/x-is2lplug` for `is2l-dev-kit` yourself.

## Windows (cross-built on a Mac, run in a virtual machine only)

Nothing has been built on Windows itself. The zips are cross-built on a Mac with `tools/release.sh windows-x64` and
`tools/release.sh windows-arm64` (above) and were started in a Windows 11 ARM64 virtual machine, the x64 one under
emulation only; `docs/PLATFORM-STATUS.md` says what was seen there. Nothing ran on a physical PC. What the sources are
written to do when built on Windows:

- In Git Bash (or another MSYS or Cygwin shell) `./build.sh desktop` picks `win-x64` or `win-arm64`.
- Without `bash`, the same build is one command:

  ```
  dotnet publish src/Desktop/Desktop.csproj -c Release -r win-x64 --self-contained true -o artifacts/desktop/win-x64
  ```

- The program is `is2l-dev-kit.exe`. It is a windowed program; when it is given a command-line option it attaches to
  the terminal it was started from to print its answer.
- The data folder is `.is2l-dev-kit` in your user profile folder.

`./build.sh desktop win-x64` from Linux (a cross-publish) has not been tried; from a Mac it is the first step of the
release command.

## macOS

Built and run on an Apple Silicon Mac (macOS 27, .NET SDK 10.0.302). Nothing has been tried on an Intel Mac: the
Intel package (`osx-x64`, below) was built on Apple Silicon and started there under Rosetta, which is Apple's
translation of Intel code on an Apple chip and not an Intel Mac.

```bash
./build.sh sleigh macos
./build.sh desktop
./build.sh mac-app
./build.sh mac-dmg
```

- `./build.sh sleigh` builds for `linux` unless a target is named, so name `macos` on a Mac. The `macos` target builds
  for macOS 12.0 and later unless `MACOSX_DEPLOYMENT_TARGET` says otherwise. Without the library the Decompiler panel
  says it is missing. The library is built for the Mac it is built on; `./build.sh sleigh osx-x64` builds it for
  Intel into `native/sleigh/out/macos-x64`, `./build.sh sleigh osx-arm64` for Apple Silicon into
  `native/sleigh/out/macos-arm64`, and `IS2L_SLEIGH_CXXFLAGS="-arch arm64 -arch x86_64" ./build.sh sleigh macos`
  builds one library for both. All of them were built on Apple Silicon and answered a call, the Intel code under
  Rosetta.
- The Intel package is the same four commands with the platform named: `./build.sh sleigh osx-x64`,
  `./build.sh desktop osx-x64`, `./build.sh mac-app osx-x64`, `./build.sh mac-dmg osx-x64`. Built on Apple Silicon,
  its app answered `--version`, `--plugins-report` and `--add-plugin` and stayed up for 20 seconds under Rosetta (a running process; nobody looked at its window). Also
  under Rosetta, a probe inside the running app sent pointer, key and text events into both panels of the
  described-panel example and into the Decompiler panel, which decompiled a small test file and a system program.
  It never ran on an Intel Mac.
- `./build.sh desktop` publishes `artifacts/desktop/osx-arm64` with the `is2l-dev-kit` executable.
- `./build.sh mac-app` makes `artifacts/platforms/osx-arm64/IS2L Dev Kit.app` (bundle id
  `com.isleep2late.devkit.desktop`; it declares macOS 12.0 as its minimum, and only macOS 27 has been tried) and signs it. Data folders that hold no program code move to
  `Contents/Resources/app` and are linked from `Contents/MacOS`, where the program looks for them. The debug symbol
  files (`*.pdb`) of the publish folder stay out of the bundle, `LICENSE` and `THIRD_PARTY_NOTICES.md` go to
  `Contents/Resources`, and the script stops when a program or library file in the bundle holds no code for the
  bundle's kind of Mac.
- The signature is ad-hoc unless `IS2L_MAC_SIGN_ID` names a Developer ID Application identity. An ad-hoc app runs on
  the Mac that made it; on another Mac, Gatekeeper refuses a downloaded copy. A public download needs that identity
  and Apple notarization, and this repository has no notarization step yet.
- `./build.sh mac-dmg` makes `artifacts/platforms/is2l-dev-kit-<version>-osx-arm64.dmg`. Ship the disk image and not
  a plain zip: the files in `Contents/MacOS` that are not programs carry their signature as an extended attribute,
  which a plain zip drops.
- The disk image is an HFS+ image made with `hdiutil create`, which macOS 27 calls deprecated. When `hdiutil` is
  missing or cannot create the image, the script makes an APFS image with `diskutil image create from` instead;
  `IS2L_MAC_DMG_TOOL=hdiutil` or `IS2L_MAC_DMG_TOOL=diskutil` picks one. Both kinds were made and opened on macOS 27.2.
- The data folder is `.is2l-dev-kit` in your home folder.

Opening a `.is2lplug` file from Finder is not wired up; add plug-ins from the Plug-ins page or with `--add-plugin`.

## Android (compiled only, never run)

```bash
./build.sh android
```

builds `src/Android/Android.csproj` (.NET MAUI 10.0.100, target `net10.0-android`) and copies the APK to
`artifacts/android/is2l-dev-kit.apk`. It needs, beside the .NET SDK:

- the .NET `maui-android` workload;
- a JDK (`java` on the `PATH`; `JAVA_HOME` is worked out from it when it is not set);
- the Android SDK: set `ANDROID_HOME` (or `ANDROID_SDK_ROOT`), or have it at `~/Android/Sdk`. Without one the script
  stops with exit code 2 and says what is missing.

What the build produces, as the project files state it:

| Thing | Value |
|---|---|
| Application id | `com.isleep2late.devkit` (isleep2late Files uses another id, so both can be installed side by side) |
| Label | IS2L Dev Kit |
| Oldest Android | 7.0 (API level 24) |
| Permissions asked | `INTERNET` only (for a plug-in index you set). The build tools add one more entry to the manifest, `com.isleep2late.devkit.DYNAMIC_RECEIVER_NOT_EXPORTED_PERMISSION`: a permission the application declares for itself, which asks the user for nothing |
| Signing | this machine's Android debug key. It is not a release key: an APK built on another machine has another signer and does not install over this one |
| Trimming and ahead-of-time compilation | off, so a plug-in can use the whole framework |

The build prints three `CA1416` warnings about `AssemblyDependencyResolver` in `src/Frame/Plugins/PluginLoader.cs`
(that class is not supported on Android). They are expected: the loader catches the failure and goes on without a
`.deps.json`.

If the build ends with `Build FAILED` and `0 Error(s)` right after the C# compile, the per-ABI inner build could not
write its state: the Android tooling writes under `$HOME/.local/share` and the temporary folder. Run it where both are
writable (a read-only home or a sandbox causes exactly this). `./build.sh android` prints this hint when it fails.

**Status: `./build.sh android` built the 0.0.5-beta APK on Linux. It has never been installed or started on a device,
real or virtual.** Nothing a user would do in it has been tried: not the panel list, not adding a
package, not a plug-in's panel, not the Hex Editor. Treat it as untested code.

What the Android sources are written to do (`src/Views`, `src/Android`):

- a home page with a panel search, the built-in tools (Hex Editor, Files, Dev Kit Decompiler, Memory, Script
  console) and the panels of loaded plug-ins in the arranged order, **+ Add panel**, **Arrange panels** and
  **Plug-ins**;
- the permissions dialog when the Plug-ins page opens and after an install;
- the same store, checks, signatures, favourites and order as the desktop, in the application's private data folder
  (not `~/.is2l-dev-kit`);
- the application offers itself for files named `*.is2lplug`, and for files handed over as
  `application/x-is2lplug` or `application/octet-stream`; a file that is not named `*.is2lplug` is refused;
- there is no command line on Android.

For a plug-in author the head changes three things:

- a package for Android says `"heads": ["android"]`, and `IPluginContext.Head` answers `"android"`;
- the function in `PanelSpec` must return a .NET MAUI `View` (the desktop wants an Avalonia `Control`), so a panel
  for Android is a separate assembly in a separate package, built against `Microsoft.Maui.Controls` 10.0.100 as a
  compile-only reference. The function is called each time the user opens the panel;
- an assembly the plug-in brings is found only as `<name>.dll` beside the plug-in's main assembly (a `.deps.json`
  is not read on Android).

No Android plug-in has been written, packed or loaded; the repository has no Android example.

## iOS (run in the simulator, never on a device)

```bash
export DEVELOPER_DIR=/Applications/Xcode-26.6.app/Contents/Developer
./build.sh ios-sim
./build.sh ios
```

Both build `src/iOS/iOS.csproj` (.NET MAUI 10.0.100, target `net10.0-ios`) and need a Mac, the .NET `maui` workload and
Xcode. Each .NET iOS pack accepts one Xcode version and names it when another one is used: pack 26.5 needs Xcode 26.6.
When the default Xcode is another version, set `DEVELOPER_DIR` as above; the scripts print the Xcode they use.

| Command | Output | Settings |
|---|---|---|
| `./build.sh ios-sim` | `artifacts/ios-sim/Is2l.DevKit.app` | Debug, `iossimulator-arm64`, interpreter on, no trimming; the build tools add an ad-hoc signature; the described-panel example is built in |
| `./build.sh ios` | `artifacts/ios/Is2l.DevKit.app` | Release, `ios-arm64`, compiled ahead of time, interpreter off, only the framework trimmed; not signed, so it cannot be installed until it is |

| Thing | Value |
|---|---|
| Bundle id | `com.isleep2late.devkit` |
| Label | IS2L Dev Kit |
| Oldest iOS and iPadOS | 15.0 |
| Head name | `ios` |

What the iOS sources are written to do (`src/Views`, `src/iOS`):

- the same pages as the Android head;
- a `.is2lplug` file opened from the Files app or a share sheet is installed through the same checks as one added in the
  app; the Hex Editor opens and saves files through the system's file picker;
- the Files app shows the app's `Documents` folder (exports, listings, patches and Hex Editor backups). Plug-ins and
  settings are in the app's private `Library` folder, which the Files app does not show;
- the iOS head does not load program code from a plug-in file (the loader refuses it and says so on the Plug-ins page), so code has to be compiled into the app.
  Only plug-ins that carry data are meant to be added there;
- the decompiler library is not linked in, so the Decompiler panel says it is missing.

An add-on whose code is compiled into the app is registered with the loader before the loader starts:

```csharp
try
{
	PluginCompiledIn.Add(new CompiledInAddon("example.described-panel", "Described panel (example)", "1.1.0",
		() => [new DescribedPanelPlugin()]));
}
catch (ArgumentException ex)
{
	Console.Error.WriteLine(ex.Message);
}
```

`Add` throws an `ArgumentException` when the id is not a plug-in id, is reserved, belongs to a built-in row or was
registered before, when the name is empty, and when the version is not digits and dots (`1.0.0-beta` is refused); a
head that does not catch it stops at start. An add-on that is added after the loader has started is listed and does
not run.

The loader then runs the entry class's `Register` as it does for a loaded plug-in, gives the host contract to an entry
class that implements `IHostAware`, and lists the add-on on the Plug-ins page as "built into this app". It can be hidden
there like any other row: hiding takes its panels away at once, and one that was hidden when the app started shows its
panels again from the next start after it is switched on. A package with the same id in the plug-in folder gives the
add-on its manifest and its data, and the program code in that package is not run; when that package replaces a
built-in row, the add-on is shown in that row and is not started while that row is hidden. Removing such a package that the
user added deletes the package and the add-on's data folder, and the page says it was removed while the add-on itself
stays, because its code is part of the app. `./build.sh ios-sim` builds the described-panel example in this way
(the build property `KitCompiledInExample`); `./build.sh ios` leaves it out unless `-p:KitCompiledInExample=true` is
added. Both commands pass further options on to the build.

Status: both commands were run on an Apple Silicon Mac and finished without errors. In the iPhone simulator (iOS 27.2) the
app opens, lists its panels and shows the Plug-ins page; adding the desktop-only hello-panel example through the file
picker stores it and says it adds nothing on this device. The built-in example is listed there as built into the app,
and its two described panels open and were used with taps and the software keyboard, last on 2026-12-24 in a build
of this branch; `docs/PLATFORM-STATUS.md` says what was used and what was not. In the night before that run the app
stayed on its launch picture after it had been installed over a copy that was still running, and the simulator
stopped answering requests; the simulator's log reports a fault of its home screen from the moment the running copy
was ended. The cause was not found; after the simulators had been shut down and started again, the app started
every time it was asked to. The simulator target signs the app
ad hoc, because the simulator on Apple Silicon refuses libraries whose signature does not match. The device build, with
and without the example, compiles; it has not been started on a device, and nothing is published.

## The Dev Kit Decompiler library

```bash
./build.sh sleigh            # linux (default)
./build.sh sleigh windows    # cross-compile with CXX=x86_64-w64-mingw32-g++ and IS2L_SLEIGH_ZLIB_INC/_LIB
./build.sh sleigh macos
./build.sh sleigh osx-x64    # to native/sleigh/out/macos-x64; also osx-arm64, win-x64, win-arm64
```

runs `native/sleigh/build.sh`, which compiles the vendored Ghidra 12.1.2 decompiler sources in `native/sleigh/ghidra`
(Apache-2.0, `native/sleigh/ghidra/LICENSE`) and the Dev Kit's C interface `native/sleigh/src/is2l_sleigh.cc` into
`native/sleigh/out/<target>/libis2l_sleigh.so` (`is2l_sleigh.dll`, `libis2l_sleigh.dylib`; a static
`libis2l_sleigh.a` for `ios` and `ios-sim`). Set `CXX`, `AR`, `IS2L_SLEIGH_CXXFLAGS`, `IS2L_SLEIGH_ZLIB_INC` and
`IS2L_SLEIGH_ZLIB_LIB` to cross-compile. The Windows link exports only the entry points in `is2l_sleigh.def`.

`./build.sh desktop` then copies the library (when it is there for that system), Ghidra's licence and the processor
descriptions (`plugins/samples/sleigh-languages`) next to the executable. It looks in the folder of the platform
first and then in the folder of the system: `native/sleigh/out/windows-x64` and then `windows` for `win-x64`,
`windows-arm64` alone for `win-arm64` (the `windows` folder holds an x64 library when it is built as above),
`macos-x64` or `macos-arm64` and then `macos` for a Mac, `linux` for Linux. A platform name given to
`./build.sh sleigh` builds into the folder of that platform; for Windows the compiler is still the one `CXX`
names. On a Mac a library that holds no code for the package's kind of Mac is named and left out.

The Decompiler looks for the processor
descriptions in `$IS2L_SLEIGH_PACK`, then `plugins/sleigh-languages` and `sleigh-languages` next to the executable,
then `<data folder>/plugins/org.isleep2late.sleigh-languages`. A copy of that package added through the Plug-ins
window (`<data folder>/plugins/installed/<id>/<version>`) is searched first, unless it is hidden or removed.

Status: the Linux library was built for 0.0.5-beta (`./build.sh sleigh`) and loaded by the desktop window. No Android,
iOS, Windows or macOS build of it was made for 0.0.5-beta.

## The frame's own checks

`./build.sh proof` ends with a line like

```
FrameProof: 262 checks, 262 passed, 0 failed
```

That line is from the present code; 0.0.5-beta had 110 checks. The proof expects six built-in rows, plug-in API 2 and frame 1.0.6.

The checks cover the package rules (hashes, paths, caps, versions, API and frame versions, `replaces`), signatures
and trusted keys, "Only signed plug-ins", the update index (with a stand-in for the download), `state.json`, hide and
show, favourites, the panel order, the `/2` install rules (`requires`, native code needs a trusted signature,
external programs on the desktop only) and the Hex Editor's engine. They run without a window.

## Version numbers

There are two version numbers, and they are kept apart on purpose.

- The product version is the Dev Kit's own release (0.0.5-beta). `Directory.Build.props` sets it as `KitVersion`
  and `HostInfo.ProductVersion` in `src/Frame/HostInfo.cs` holds the same text. It is shown in the window title, by
  `--version`, as the Android display version and as the version of the built-in tools on the Plug-ins page.
- The frame version is 1.0.6. `Directory.Build.props` sets it as `FrameVersion`, `src/Frame/FrameVersion.cs` holds
  the same number, and it equals `PluginApi.FrozenFrame` in the SDK. A package's `"frame"` field is compared with
  `PluginApi.FrozenFrame` only, never with the product version, so a package made for frame 1.0.6 keeps loading
  whatever the product version says.

The desktop and Android projects refuse to compile when either file differs from `Directory.Build.props`. The
plug-in API version is `PluginApi.Version` in the SDK (2).

The Android version code is not fixed: the build takes it from the hour of the last commit (UTC, `yyMMddHH`, for
example 26122014), so every build from a newer commit installs over an older one with `adb install -r`. A Release
build outside a git checkout stops with an error instead of getting a version code that could not install over an
earlier build.

## Running beside isleep2late Files

The Dev Kit has its own executable name and its own data folder (`~/.is2l-dev-kit`; isleep2late Files uses
`~/.isleep2late`), so both can be used on one machine without sharing plug-ins or settings.
