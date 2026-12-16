# IS2L Dev Kit 0.0.2-beta

> **WORK IN PROGRESS. THIS IS A BETA.**
> Version 0.0.2-beta is the second public snapshot of the IS2L Dev Kit. Much of it is unfinished and almost all of
> what is here has only been compiled, never run. Interfaces marked frozen will not break, but everything else, including the
> user interface, the documents and the build scripts, may change without notice. Do not rely on it for anything you
> cannot afford to lose, and keep backups of any file you open in the Hex Editor. See [Beta status](#beta-status).

## What it is

IS2L Dev Kit is a small, all-purpose application frame for developers and reverse engineers. It opens files of any
kind (programs, packages, archives, data files), shows them as bytes in a built-in Hex Editor, takes packages and
programs apart in the Files panel, disassembles and decompiles them in the Dev Kit Decompiler, searches and watches
values in memory, runs scripts, and hosts plug-ins that add everything else: viewers, analysers, containers,
exporters, panels, scripts, data and cores. It is meant for people who want to learn reverse engineering, memory
reading and modifying programs of any kind. It is the frame of the
application *isleep2late Files* 1.0.6 with every feature that is not the frame taken out, so a `.is2lplug` built
against this kit loads in both.

The plug-in API is frozen at frame 1.0.6 (`docs/plugin-api/`). After 1.0.6 the frame itself is meant to stay put and
new features ship as plug-ins.

What is in the box:

- a desktop head (Avalonia; Linux, Windows, macOS) and an Android head (.NET MAUI);
- the panel row, the Plug-ins window (add, hide, star, update, remove, "Only signed plug-ins"), Arrange panels;
- the built-in Hex Editor;
- **Files**: open an APK, XAPK, AAB, IPA, DEB, EXE/DLL, ELF, JAR, DEX or archive, browse its members, edit a member
  in the Hex Editor and take the edit back, repack, keep notes per file; on the phone also read and edit
  `AndroidManifest.xml` values and `Info.plist` keys, zipalign an APK, compare two files and make an IPS, UPS or BPS
  patch, and apply a patch (signing is left to your own `apksigner` or `codesign`);
- **Dev Kit Decompiler** ("IS2L Dev Kit Decompiler, powered by Ghidra's SLEIGH/decompiler"): loaders for ELF, PE
  (EXE/DLL), Mach-O, DEX and APK; disassembly, decompiled C, references, strings, classes, search, renames and notes,
  byte writes saved as an IPS or BPS patch, an annotated listing; the native library is built from vendored Ghidra 12.1.2 C++ sources (`native/sleigh`, Apache-2.0) and
  the processor descriptions ship in `plugins/samples/sleigh-languages` (x86, x86-64, ARM, AArch64, MIPS, PowerPC,
  68000, RISC-V, Z80, 6502);
- **Memory**: search (exact, changed, unchanged, greater, less, unknown), watch, freeze, pointer scan and soft
  watchpoints on the file open in the Hex Editor, or on the memory of a core plug-in you install;
- **Script console**: runs the `script/1` scripts plug-ins contribute and takes typed commands;
- a permissions dialog: a plug-in that asks for permissions is held until you allow them, and each permission that
  can be withheld can be switched off;
- a document layer: byte sources, a piece-table buffer with undo, annotations, a file-type registry, containers;
- the plug-in SDK (`build/Isleep2late.Plugins.Sdk`), the native headers (`native/include`), the frozen specs
  (`docs/plugin-api`), the package and signing tool (`tools/plugins/pack.py`);
- three example plug-ins: C# (`plugins/examples/hello-panel`), Visual Basic (`docs/examples/hello-vb`) and a
  code-free script package (`plugins/examples/hello-scripts`).

What it is not: it is not a sandbox (a plug-in runs with the app's own rights, read
[docs/SECURITY-MODEL.md](docs/SECURITY-MODEL.md)); it has no store and contacts nothing unless you set an index
address or press **Install** in the Decompiler's Ghidra offer; it carries no content of any kind: no games, no BIOS or firmware files, no emulator cores, no tables for
any particular program. Cores are plug-ins you bring yourself.

## Install and build

There are no prebuilt binaries for 0.0.2-beta. Build from source.

You need the .NET SDK 10.0.302 or a later 10.0 feature band (see `global.json`), `bash`, `python3` and `openssl`
(for signing). The decompiler library also needs a C++17 compiler and zlib (`./build.sh sleigh`). Android also needs the .NET `android` workload and a JDK 17.

| Platform | Command | Output | Status |
|---|---|---|---|
| Linux x64 | `./build.sh desktop` | `artifacts/desktop/linux-x64/is2l-dev-kit` | compiled for this beta |
| Windows x64 | `dotnet publish src/Desktop/Desktop.csproj -c Release -r win-x64 --self-contained` | `is2l-dev-kit.exe` | not built |
| macOS (arm64/x64) | `dotnet publish src/Desktop/Desktop.csproj -c Release -r osx-arm64 --self-contained` | `is2l-dev-kit` | not built |
| Android | `./build.sh android` | an `.apk` under `artifacts/android` | C# compiled; APK packaging not checked for this beta |
| iOS | none | | no iOS head in the kit |

Then:

```bash
./build.sh sleigh
./build.sh desktop
./build.sh example
artifacts/desktop/linux-x64/is2l-dev-kit --add-plugin artifacts/plugins/example.hello-panel-1.0.0.is2lplug
artifacts/desktop/linux-x64/is2l-dev-kit
```

`./build.sh proof` builds and runs the frame's console checks. More detail per platform is in
[docs/BUILDING.md](docs/BUILDING.md).

## Languages

| What you write | Language | Where it plugs in |
|---|---|---|
| Panels, views, analysers, containers, exporters, file-type openers | C# (any .NET 10 language works: Visual Basic and F# too) | `IIs2lPlugin.Register`, `IPluginContext` / `IPluginContext2` |
| UI inside a panel | Avalonia controls on desktop, .NET MAUI views on Android | the object a `PanelSpec` creates |
| Native cores, view hooks, video taps, decompiler bridge | C (or anything with a C ABI: C++, Rust, Zig) | `native/include/is2l_core.h`, `is2l_view.h`, `is2l_video.h`, `is2l_sleigh.h` |
| Package description, data, file formats, view profiles | JSON | `plugin.json` (`is2l-plugin/1` or `/2`), data files |
| Scripts | `script/1` JSON (steps, `on:` events, `doc.*`, `mem.*` and `debug.*` verbs) | `contributes.scripts` in any package; run from the Script console |
| Packing and signing | Python 3 | `./build.sh plugin-pack` |

## Writing plug-ins, step by step

1. Make a folder with a project that references the SDK:

   ```xml
   <Project Sdk="Microsoft.NET.Sdk">
     <PropertyGroup>
       <TargetFramework>net10.0</TargetFramework>
       <Nullable>enable</Nullable>
       <EnableDynamicLoading>true</EnableDynamicLoading>
     </PropertyGroup>
     <ItemGroup>
       <ProjectReference Include="path/to/build/Isleep2late.Plugins.Sdk/Isleep2late.Plugins.Sdk.csproj" Private="false" ExcludeAssets="runtime" />
       <PackageReference Include="Avalonia" Version="12.1.6" ExcludeAssets="runtime" />
     </ItemGroup>
   </Project>
   ```

   Copy `plugins/examples/hello-panel/HelloPanel.csproj` to get the exact references.
2. Write one public class that implements `IIs2lPlugin`.
3. Write `plugin.json` next to it (examples below). `id` is reverse-DNS, `version` is `major.minor.patch`.
4. `dotnet build -c Release`, then copy the built `.dll` next to `plugin.json`.
5. Pack: `./build.sh plugin-pack <folder> [out.is2lplug] [--sign key.pem]`. The tool writes every file's SHA-256 into
   the manifest and, with `--sign`, a `plugin.sig`.
6. Install: **+ Add panel (.is2lplug)** in the app, or `is2l-dev-kit --add-plugin file.is2lplug`. Restart to load it.

The kinds are a closed list: `panel`, `part`, `autopilot`, `data`, `core`. A minimal example of each:

### Panel

```csharp
using Avalonia.Controls;
using Isleep2late.Plugins;

public sealed class Hello : IIs2lPlugin
{
	public void Register(IPluginContext context) =>
		context.AddPanel(new PanelSpec("hello", "Hello", () => new TextBlock { Text = "Hello from a plug-in" }));
}
```

```json
{ "schema": "is2l-plugin/1", "id": "org.example.hello", "name": "Hello", "version": "1.0.0",
  "kind": "panel", "api": 1, "frame": "1.0.6", "heads": ["desktop"], "assembly": "Hello.dll" }
```

### Part

A part is a newer copy of an assembly the host is built on. The bare kit declares no replaceable parts, so it refuses
every part; the manifest shape is:

```json
{ "schema": "is2l-plugin/1", "id": "org.example.hexpart", "name": "Hex Editor part", "version": "1.0.1",
  "kind": "part", "api": 1, "frame": "1.0.6", "assembly": "HexPart.dll", "part": "HexPart", "replaces": "hexeditor" }
```

### Script

```json
{ "schema": "is2l-plugin/2", "id": "org.example.tour", "name": "Tour", "version": "1.0.0",
  "kind": "data", "api": 2, "frame": "1.0.6", "permissions": ["documents.read"],
  "contributes": { "scripts": [{ "id": "org.example.tour", "title": "Tour", "path": "tour.json" }] } }
```

The Script console lists every `contributes.scripts` entry of an active `data`, `part`, `panel` or `autopilot`
package and runs it with the permissions the package was allowed. `plugins/examples/hello-scripts` is a complete
example; the language is in [docs/plugin-api/script-1.md](docs/plugin-api/script-1.md). A script registered from code
with `context.AddAutoMode(...)` is listed in the Plug-ins window but not run by the console.

### Data

```json
{ "schema": "is2l-plugin/2", "id": "org.example.formats", "name": "Extra formats", "version": "1.0.0",
  "kind": "data", "api": 2, "frame": "1.0.6", "data": { "type": "format" },
  "contributes": { "formats": [{ "id": "myfmt", "name": "My format", "extensions": [".myf"],
                                 "magic": [{ "offset": 0, "hex": "4D594631" }], "priority": 50 }] } }
```

Known `data.type` values: `view-profile`, `patch`, `format`, `sleigh-language`. The type is an open string. This
frame reads a package's type from `extensions.data.type` (for `IPluginContext2.DataFiles`); a top-level `data` object
as written above is accepted and not read. Which of the two places is the frozen one is still open.

### Core

A native core exports one function from a shared library and fills a vtable; a null slot means "unsupported".

```c
#include "is2l_core.h"

static const char *caps(void) { return "{\"screens\":1}"; }
static void run_frame(void) { }

static const is2l_core_api api = {
	.struct_size = sizeof(is2l_core_api),
	.api_version = IS2L_CORE_API_VERSION,
	.caps_json = caps,
	.run_frame = run_frame,
};

IS2L_EXPORT const is2l_core_api *is2l_core_get_api(uint32_t version)
{
	return version == IS2L_CORE_API_VERSION ? &api : 0;
}
```

```json
{ "schema": "is2l-plugin/2", "id": "org.example.core", "name": "Example core", "version": "1.0.0",
  "kind": "core", "api": 2, "frame": "1.0.6", "permissions": ["native"],
  "files": { "linux-x64": [{ "path": "libexample.so", "sha256": "<64 hex digits>" }] },
  "contributes": { "systems": [{ "id": "x", "name": "Example", "extensions": [".x"], "screens": 1 }],
                   "cores": [{ "system": "x", "bridge": "is2l-core/1" }] } }
```

Native code needs a trusted signature and is refused on iOS. The per-platform `files` object above has to be written
by hand: `./build.sh plugin-pack` always writes `files` as one plain list, so it cannot make this package yet. The kit
has no core runner of its own: it ships no cores and does not start one. The Memory panel and scripts reach a core
through `KitCores.Register(system, ...)` (`src/Frame/MemoryTools/KitMemory.cs`), which a core host plug-in calls;
until one does, they work on the open file.

The whole context API, what the bare frame answers for each member, and the Visual Basic example are in
[docs/WRITING-A-PLUGIN.md](docs/WRITING-A-PLUGIN.md); the exact package rules in
[docs/PACKAGE-FORMAT.md](docs/PACKAGE-FORMAT.md); the frozen `/2` contract in
[docs/plugin-api](docs/plugin-api/README.md). Feature-detect with `context.Has("doc/1")`, never by comparing versions.
In this frame `Has` reports every frozen capability, also those whose surface is not wired yet (`re/1`, the app
control server), so be ready for `NotSupportedException` and `null` too ([what this frame
implements](docs/plugin-api/README.md#what-this-frame-implements)). Some API names are inherited from the application
the frame was cut from: `IPluginContext.Game` means "what the host has open", `AddAutoMode` means "add a script", and
`autopilot` is the kind for script packages.

## Adding and importing file types

- **Open anything.** The Hex Editor opens any file as bytes, whatever its extension (`.exe`, `.deb`, `.apk`, `.ipa`,
  `.elf`, `.so`, `.dylib`, `.zip`, images, saves of your own, anything). Programs and app packages open read-only until
  you confirm editing; files over 256 MiB open read-only on phones until you confirm.
- **Declare a format.** The frozen manifest lets any plug-in declare formats under `contributes.formats` (see the
  data example): an `id`, `extensions` (each starts with `.`, or `""` for none), optional `mime`, `magic` (hex at an
  offset, at most 64 bytes, offset under 64 KiB) and a `priority` from 0 to 100. The install checks these rules.
  **This frame does not add declared formats to its file-type registry yet**; the registry knows only its built-in
  formats, matched by magic first, then extension.
- **Declare behaviour for it.** The manifest also has `openers` (viewer, analyser, loader, exporter), `analyzers`
  (annotations: structure, symbols, sections), `containers` (list and open members, optionally repack), `exporters`
  (write a diff as a patch) and `views`, each naming an `entry` class that implements `IDocumentView`, `IAnalyzer`,
  `IContainer` or `IExporter` from the SDK. **This frame does not create those classes yet.** Until it does, a plug-in
  that handles a format does it from its own panel, through `IPluginContext2.Documents` (below).
- **Members of containers** are addressed as `outer.zip!/inner/file.bin`, and edits to a member are written back with
  a repack.
- **From code**, `IPluginContext2.Documents` opens, picks and sends documents; reading needs the `documents.read`
  permission and editing `documents.write`.

## The Hex Editor

The Hex Editor is the built-in panel (`hexeditor`).

1. **Open file…** (or pass a path on the command line). **Close file** closes it.
2. Move with the arrow keys or **Go to offset** (decimal or `0x` hex).
3. **Type bytes at the cursor** in hex, or switch to **Text** to type characters. **Overwrite** replaces bytes in
   place; **Insert** grows the file; **Delete byte** removes the byte at the cursor.
4. **Undo** and **Redo** cover every edit. Nothing touches the disk until **Save** or **Save as…**.
5. **Decoder (bytes at the cursor)** shows the bytes as signed and unsigned integers of each width, both byte orders,
   floats and text.
6. **Search and replace**: search for hex or text (choose the text encoding, **Any case**, **Regex on text**), in the
   open file or across a folder (**Open folder…**, with include and exclude file patterns). **Preview replace** shows
   every change before **Apply**; **Same length only** refuses replacements that would shift bytes.
7. **Table**: **Load a table (.tbl)…** maps bytes to characters for custom text encodings; search **Through the
   table** to find text in that encoding. **Take the table out** returns to the normal encodings.

On Android the same editor is a page reached from the home list, using the system file picker.

## Files

1. Open **Files** and press **Pick a file…**.
2. The list shows what is inside; **Up** and **Open selected** move through folders and nested packages.
3. **Edit in Hex Editor** sends the selected member to the Hex Editor; after saving there, **Take back Hex Editor
   edits** puts it back.
4. **Save / Repack** writes the package with the changes; **Save as…** writes a copy. Programs and packages ask for
   **Confirm editing** first. A repacked APK or IPA must be signed again with your own tools.
5. Notes are kept by the file's hash.

## Dev Kit Decompiler

1. `./build.sh sleigh` once, then `./build.sh desktop` copies the library and the processor descriptions next to
   the executable. Without the library the panel says so and only the loaders work.
2. Open **Dev Kit Decompiler**, type or pick a path (ELF, EXE/DLL, Mach-O, DEX/APK) and press Enter. The loader picks
   the processor; you can change it in the language box.
3. Pick a function (or filter the list), then switch between **Disassembly**, **Decompile**, **References**,
   **Strings**, **Classes** and **Search**. **Rename** and **Save note** are kept per file.
4. **Write bytes** changes the loaded copy; **Save patch** writes the changes as IPS or BPS against the original.
5. **Install Ghidra…** offers to download Ghidra 12.1.2 from its GitHub release into `tools/` in the Dev Kit's data
   folder, checking the file's SHA-256. It shows the size and address and downloads nothing until you press
   **Install**. It does not download a Java runtime: Ghidra needs a JDK (21 or newer) that you install yourself.

## Memory

The Memory panel reads the file open in the Hex Editor (addresses are file offsets) or a core plug-in's memory
(pick it under Source). Choose a value size, search, narrow the matches with Changed/Unchanged/Greater/Less, add
watches, tick **Freeze** to hold a value, run a pointer scan for an address, or set a soft watchpoint that is
checked on every refresh. Attaching to other programs' memory is not offered.

## Signing

- A package's integrity always comes from the SHA-256 of every file in `plugin.json`; a mismatch refuses the install
  and writes nothing.
- A signature (`plugin.sig`, ECDSA P-256 over the manifest) says who made it. Create a key with
  `openssl ecparam -name prime256v1 -genkey -noout -out mykey.pem`, sign with `--sign mykey.pem`, and give users the
  public line from `./build.sh plugin-pack --trust-line mykey.pem "Your name"` to add to their trusted keys.
- Keep your private key out of every repository and every package. This repository contains public material only.
- "Only signed plug-ins" makes the app refuse anything not signed by a trusted key. In an `is2l-plugin/2` package,
  native code (`permission: native`) always needs a trusted signature.
- The private key behind the built-in `isleep2late` key is not in this repository or its history; only its public
  half is (`src/Frame/Plugins/PluginSignature.cs`).
- An update must come from the same signer as the installed copy.

## Beta status

Done and compiled for 0.0.2-beta: the desktop head, the Android head (APK built), the frame console proof project,
the SDK with the frozen `/2` interfaces, the C# and Visual Basic examples, the Files screens and tools, the Dev Kit
Decompiler panel and loaders, the Memory panel, the Script console and the permissions dialog.

Unfinished or untested:

- Nothing in this beta has been run: no window was opened, the console proof was compiled but not run, the decompiler
  library was not built for this snapshot, and no device was used. Expect bugs.
- Windows and macOS builds have not been made. The Android APK was built but never installed.
- The `/2` host surface (`IPluginContext2`: documents, file types, containers, analysers, exporters, storage,
  permissions) is newly wired into the bare frame and untested.
- The decompiler library is source only: build it with `./build.sh sleigh`. There is no Android or iOS build of it in
  the kit, so the phone Decompiler page can load files but not disassemble. `IRe` for plug-ins is not wired to it yet.
- Parts are always refused. Cores are not run by the kit: the Memory panel's core list stays empty until a core host
  registers one, and `debug.*` verbs reach nothing until a core gives a debug backend.
- The Script console's `doc.*` verbs act on documents opened through Files, not on the Hex Editor's file.
- The phone Memory page reads only the file open in the Hex Editor.
- `view/1`, `video/1` and `debug/1` are specified for full hosts; the kit has no renderer to hook.
- There is no iOS head.
- The documents in `docs/` were updated for this snapshot but not proof-read against a running build.
- `tools/FrameProof` still expects the frame of the first snapshot (two built-in rows, API 1) and is expected to fail
  until it is updated; see [docs/BUILDING.md](docs/BUILDING.md#the-frames-own-checks).
- Manifest parts that are declared and checked but not acted on yet (formats, openers, analyzers, containers,
  exporters, views, sendTo, languages, view profiles, tools) are listed in
  [docs/plugin-api/README.md](docs/plugin-api/README.md#what-this-frame-implements).

## Documents

| Document | What it covers |
|---|---|
| [docs/BUILDING.md](docs/BUILDING.md) | building on Linux, Windows, macOS and Android |
| [docs/WRITING-A-PLUGIN.md](docs/WRITING-A-PLUGIN.md) | the context API, languages, pack, install, update, remove |
| [docs/PACKAGE-FORMAT.md](docs/PACKAGE-FORMAT.md) | the `.is2lplug` format exactly |
| [docs/plugin-api](docs/plugin-api/README.md) | the frozen 1.0.6 contract: manifest `/2`, `sdk/2`, `core/1`, `view/1`, `video/1`, `script/1`, `re/1`, `doc/1`, `files/1`, `debug/1` |
| [docs/USING-PANELS.md](docs/USING-PANELS.md) | for users: the windows and the command line |
| [docs/SECURITY-MODEL.md](docs/SECURITY-MODEL.md) | what a plug-in can do and what the checks prove |
| [docs/COMPATIBILITY.md](docs/COMPATIBILITY.md) | what is shared with isleep2late Files 1.0.6 |

## Licence

MIT, see [LICENSE](LICENSE). Third-party packages: [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
