# IS2L Dev Kit 0.0.1-beta

> **WORK IN PROGRESS. THIS IS A BETA.**
> Version 0.0.1-beta is the first public snapshot of the IS2L Dev Kit. Much of it is unfinished and much of what is
> here has only been compiled, never run. Interfaces marked frozen will not break, but everything else, including the
> user interface, the documents and the build scripts, may change without notice. Do not rely on it for anything you
> cannot afford to lose, and keep backups of any file you open in the Hex Editor. See [Beta status](#beta-status).

## What it is

IS2L Dev Kit is a small, all-purpose application frame for developers and reverse engineers. It opens files of any
kind (programs, packages, archives, data files), shows them as bytes in a built-in Hex Editor, and hosts plug-ins that
add everything else: viewers, analysers, containers, exporters, panels, scripts, data and cores. It is the frame of the
application *isleep2late Files* 1.0.6 with every feature that is not the frame taken out, so a `.is2lplug` built
against this kit loads in both.

The plug-in API is frozen at frame 1.0.6 (`docs/plugin-api/`). After 1.0.6 the frame itself is meant to stay put and
new features ship as plug-ins.

What is in the box:

- a desktop head (Avalonia; Linux, Windows, macOS) and an Android head (.NET MAUI);
- the panel row, the Plug-ins window (add, hide, star, update, remove, "Only signed plug-ins"), Arrange panels;
- the built-in Hex Editor;
- a document layer: byte sources, a piece-table buffer with undo, annotations, a file-type registry, containers;
- the plug-in SDK (`build/Isleep2late.Plugins.Sdk`), the native headers (`native/include`), the frozen specs
  (`docs/plugin-api`), the package and signing tool (`tools/plugins/pack.py`);
- two example plug-ins: C# (`plugins/examples/hello-panel`) and Visual Basic (`docs/examples/hello-vb`).

What it is not: it is not a sandbox (a plug-in runs with the app's own rights, read
[docs/SECURITY-MODEL.md](docs/SECURITY-MODEL.md)); it has no store and contacts nothing unless you set an index
address; it carries no content of any kind. The decompiler interface (`re/1`, "IS2L Dev Kit Decompiler, powered by
Ghidra's SLEIGH/decompiler") is specified and has a header, but the native library is not part of this beta.

## Install and build

There are no prebuilt binaries for 0.0.1-beta. Build from source.

You need the .NET SDK 10.0.302 or a later 10.0 feature band (see `global.json`), `bash`, `python3` and `openssl`
(for signing). Android also needs the .NET `android` workload and a JDK 17.

| Platform | Command | Output | Status |
|---|---|---|---|
| Linux x64 | `./build.sh desktop` | `artifacts/desktop/linux-x64/is2l-dev-kit` | compiled for this beta |
| Windows x64 | `dotnet publish src/Desktop/Desktop.csproj -c Release -r win-x64 --self-contained` | `is2l-dev-kit.exe` | not built |
| macOS (arm64/x64) | `dotnet publish src/Desktop/Desktop.csproj -c Release -r osx-arm64 --self-contained` | `is2l-dev-kit` | not built |
| Android | `./build.sh android` | an `.apk` under `artifacts/android` | C# compiled; APK packaging not checked for this beta |
| iOS | none | | no iOS head in the kit |

Then:

```bash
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
| Scripts | `script/1` JSON (autopilot scripts with `view.*` verbs and `on:` events) | `kind: autopilot`, `contributes.scripts` |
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

### Autopilot (script)

```json
{ "schema": "is2l-plugin/2", "id": "org.example.tour", "name": "Tour", "version": "1.0.0",
  "kind": "autopilot", "api": 2, "frame": "1.0.6",
  "contributes": { "scripts": [{ "file": "tour.json", "on": ["document.opened"] }] } }
```

A plug-in can also register a script from code with `context.AddAutoMode(new AutoModeSpec("tour", "Tour", json))`.
The kit stores and lists scripts; it does not run them.

### Data

```json
{ "schema": "is2l-plugin/2", "id": "org.example.formats", "name": "Extra formats", "version": "1.0.0",
  "kind": "data", "api": 2, "frame": "1.0.6", "data": { "type": "format" },
  "contributes": { "formats": [{ "id": "myfmt", "name": "My format", "extensions": [".myf"],
                                 "magic": [{ "offset": 0, "hex": "4D594631" }], "priority": 50 }] } }
```

Known `data.type` values: `view-profile`, `patch`, `cheats`, `format`, `sleigh-language`. The type is an open string.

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
  "files": { "linux-x64": ["libexample.so"] },
  "contributes": { "systems": [{ "id": "x", "name": "Example", "extensions": [".x"], "screens": 1 }],
                   "cores": [{ "system": "x", "bridge": "is2l-core/1" }] } }
```

Native code needs a trusted signature and is refused on iOS. The bare kit has no core runner; cores are run by a full
host such as isleep2late Files.

The whole context API, what the bare frame answers for each member, and the Visual Basic example are in
[docs/WRITING-A-PLUGIN.md](docs/WRITING-A-PLUGIN.md); the exact package rules in
[docs/PACKAGE-FORMAT.md](docs/PACKAGE-FORMAT.md); the frozen `/2` contract in [docs/plugin-api](docs/plugin-api/README.md).
Feature-detect with `context.Has("doc/1")`, never by comparing versions. Some API names are inherited from the
application the frame was cut from: `IPluginContext.Game` means "what the host has open", `AddAutoMode` means "add a
script", and `autopilot` is the kind for script packages.

## Adding and importing file types

- **Open anything.** The Hex Editor opens any file as bytes, whatever its extension (`.exe`, `.deb`, `.apk`, `.ipa`,
  `.elf`, `.so`, `.dylib`, `.zip`, images, saves of your own, anything). Programs and app packages open read-only until
  you confirm editing; files over 256 MiB open read-only on phones until you confirm.
- **Teach the frame a format.** Declare it under `contributes.formats` in any plug-in (see the data example): an `id`,
  `extensions` (each starts with `.`, or `""` for none), optional `mime`, `magic` (hex at an offset, at most 64 bytes,
  offset under 64 KiB) and a `priority` from 0 to 100. The registry picks the best match by magic first, then
  extension.
- **Attach behaviour to it.** In a `/2` panel plug-in add `openers` (viewer, analyser, loader, exporter),
  `analyzers` (produce annotations: structure, symbols, sections), `containers` (list and open members of archives and
  packages, optionally repack), `exporters` (write a diff as a patch) and `views`. Each names an `entry` class in your
  assembly that implements `IDocumentView`, `IAnalyzer`, `IContainer` or `IExporter` from the SDK.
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

## Signing

- A package's integrity always comes from the SHA-256 of every file in `plugin.json`; a mismatch refuses the install
  and writes nothing.
- A signature (`plugin.sig`, ECDSA P-256 over the manifest) says who made it. Create a key with
  `openssl ecparam -name prime256v1 -genkey -noout -out mykey.pem`, sign with `--sign mykey.pem`, and give users the
  public line from `./build.sh plugin-pack --trust-line mykey.pem "Your name"` to add to their trusted keys.
- Keep your private key out of every repository and every package. This repository contains public material only.
- "Only signed plug-ins" makes the app refuse anything not signed by a trusted key. Native code (`permission: native`)
  always needs a trusted signature.
- An update must come from the same signer as the installed copy.

## Beta status

Done and compiled for 0.0.1-beta: the desktop head, the Android head's C# code, the frame console proof project, the
SDK with the frozen `/2` interfaces, both examples.

Unfinished or untested:

- Nothing in this beta has been run: no window was opened, the console proof was compiled but not run, and no device
  was used. Expect bugs.
- Windows and macOS builds have not been made. The Android APK packaging step was not confirmed.
- The `/2` host surface (`IPluginContext2`: documents, file types, containers, analysers, exporters, storage,
  permissions) is newly wired into the bare frame and untested.
- The decompiler (`re/1`) native library is not included; `IRe` reports itself unavailable.
- Parts are always refused, scripts are stored but never run, data is stored but not read, and cores are not run by
  the bare kit.
- `view/1`, `video/1` and `debug/1` are specified for full hosts; the kit has no renderer to hook.
- There is no iOS head.
- The documents in `docs/` were written for the earlier snapshot and may lag behind this README.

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
