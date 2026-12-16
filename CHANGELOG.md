# Changelog

The IS2L Dev Kit's own version is the one in the README title. The frame version (`FrameVersion` in
`Directory.Build.props`, 1.0.6) and the plug-in API version (`PluginApi.Version`, 2) are the shared format's numbers and
do not change with the kit's version.

## Unreleased

- `./build.sh plugin-pack` keeps `"schema": "is2l-plugin/2"` when the manifest says it. Before, it wrote
  `is2l-plugin/1` into every package, so `/2` packages skipped the host's `/2` install checks.
- Install Ghidra now downloads into the Dev Kit's own data folder (`~/.is2l-dev-kit/tools`) instead of the data
  folder of isleep2late Files, and looks for it there. Its confirmation no longer says it installs a Java runtime.
- The About text names every built-in tool; the Files summary no longer says it re-signs packages.
- Documents: API 2 and schema `/2` throughout, the six built-in rows, the script language in
  `docs/plugin-api/script-1.md`, a table of what this frame implements of the frozen specs, the permissions dialog,
  key and signing wording, the data folder layout, third-party notices for the Android build and the decompiler
  library.

## 0.0.2-beta (2026-12-13)

- Built-in tools beside the Hex Editor: **Files** (open APK, XAPK, AAB, IPA, DEB, EXE/DLL, ELF, JAR, DEX and archives,
  edit members, repack; on the phone also manifest and plist values, zipalign, patch making and applying), the
  **Dev Kit Decompiler** (loaders for ELF, PE, Mach-O, DEX and APK; disassembly, decompiled C, references, strings,
  renames, notes, byte writes saved as IPS or BPS), **Memory** (search, watch, freeze, pointer scan, soft watchpoints)
  and the **Script console** (`script/1`).
- Vendored Ghidra 12.1.2 decompiler and SLEIGH sources in `native/sleigh` and compiled processor descriptions in
  `plugins/samples/sleigh-languages`; `./build.sh sleigh` builds the library.
- The permissions dialog for `/2` packages, and a confirmation for every external program a plug-in starts.
- The `hello-scripts` example.
- Compiled only; nothing of this snapshot was run.

## 0.0.1-beta (2026-12-13)

- The frame of isleep2late Files 1.0.6: desktop head (Avalonia) and Android head (.NET MAUI), the Plug-ins window
  (add, hide, star, update, remove, "Only signed plug-ins"), Arrange panels, the command line, the built-in Hex Editor.
- The plug-in host for `is2l-plugin/1` and `is2l-plugin/2`, the SDK with the frozen `/2` interfaces, the native
  headers, the frozen specs in `docs/plugin-api`, the pack and signing tool.
- The document layer (byte sources, piece-table buffer with undo, annotations, file-type registry, containers).
- C# and Visual Basic example plug-ins and the developer documents.
- Compiled only; nothing of this snapshot was run.

## First snapshot (2026-12-12)

- The bare frame with plug-in API 1, the Plug-ins window, Arrange panels, the command line and the Hex Editor as the
  one built-in tool. Its desktop window and command line were run on a virtual X display, and the frame's console
  proof (`./build.sh proof`) passed 97 of 97 checks. It is the first commit of this repository.
