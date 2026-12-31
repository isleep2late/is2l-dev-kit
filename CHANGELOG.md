# Changelog

The IS2L Dev Kit's own version is the one in the README title. The frame version (`FrameVersion` in
`Directory.Build.props`, 1.0.6) and the plug-in API version (`PluginApi.Version`, 2) are the shared format's numbers and
do not change with the kit's version.

## Unreleased

- Described panels, `panel/1.2`, offered next to `panel/1` and `panel/1.1`. `docs/WRITING-A-PLUGIN.md` lists what it
  adds. A panel can ask a question with several answers, where closing the question is an answer of its own, show a
  message, copy text, save a file, open a web address and show a folder. On Android, picking files for a panel holds to
  the patterns asked for and gives one file when one was asked for; before, the patterns were ignored. On the desktop,
  Escape closes a panel's question like its close button does. A panel can show another of its surfaces in a window of
  its own, or a page on the phone, give it an argument and get a result back; the opened screen is asked before the user
  closes it. A screen is told when it comes on screen and when it leaves; on a phone that is also when another page
  covers it or the app is no longer in front. A new kind, `Picture`, shows a picture that
  the app supplies for a key, at once or later; here the key is a picture file of the add-on's own package. A new
  kind, `Secret`, is a box for a password or a key: the app keeps what is typed, and the add-on learns only whether it
  is set; a screen reader is given the name of the box and not what is typed. A card can have a tone, a group can have a frame, a button and a row can be drawn as chosen, a button can carry a second line, several `Tiny` buttons that share a row by
  weight fit on a phone, and every
  act says when the user did it. On Android a progress bar without a known end keeps moving; before, it stood empty.
  A new kind, `Hold`, is a button that tells when it is pressed and when it is let go; the let-go is always told, also
  when the press is taken away, the button goes away or the screen is hidden or closed. A picked file gives its path
  when it has one, a stream that can seek, and a way to write back that is all or nothing; on the desktop, saving a file
  is all or nothing too. A new kind, `Native`, is a place where the app puts a control of its own; this app has one, a
  slider, so that the kind can be tried. A picture that was not there when the page was drawn is looked for again at
  each redraw. The example `plugins/examples/described-panel`, now 1.2.0, has a third panel that shows all of it, and
  its package carries two pictures.
- Described panels, `panel/1.1`, offered next to `panel/1`: entries for numbers, hex and addresses, several lines and
  changes told while typing; pickers that can be searched or filled when they open; lists, tables and panes; monospaced
  and larger text, least widths, landmarks and scrolling to a node. `docs/WRITING-A-PLUGIN.md` lists them. Panels
  written for `panel/1` are drawn as before, except for the changes below.
- Described panels: a button pressed straight after typing is no longer lost while the typed text is being committed,
  or while the add-on is still being told a live change; the guide says which presses arrive and which are dropped;
  the mouse wheel over a closed picker scrolls the panel instead of changing the choice; an open picker is not filled
  again; long button texts wrap; a disabled group disables what is inside it on Android too, and there selectable text
  can be selected.
- Described panels: a tree that holds itself or is more than 32 levels deep is refused with one line, as one that uses
  an id twice is.
- Described panels: on Android a page that a panel opened closes also when the panel ends while the page is still
  being put up; before, such a page stayed open.
- Described panels: on Android a text that shares a row stands in the middle of the row; before, it stood at the top.
- Described panels: a panel that asks to show a line moves only when the line is not whole in view; before, the line
  went to the top each time and what stood above it was out of sight.
- Described panels: a width, a height, a least width or a weight that is not a number or has no end is refused with one
  line; before, the desktop's layout failed on it.
- Described panels on Android: when the page of a panel is closed, the panel's screen is disposed; before, it lived on
  until the app ended.
- Described panels on the desktop: a chosen button keeps its mark while the mouse is on it or it is pressed, and the
  words of a tick that is disabled are drawn in the theme's grey.

## 0.0.5-beta (2026-12-17)

0.0.5-beta is a pre-release. Version 1.0.0 is reserved for the finished kit, which will also carry the newer
frame features of isleep2late Files that this build does not have: Open in Ghidra and Choose Ghidra folder in the
Decompiler and Files, downloads of a pinned Java runtime for Ghidra, the phone's pick folders in Files, the Memory
panel's idle status, the Windows build fix for the decompiler library and other changes to Files. This build was
prepared as 1.0.0 and renumbered before it was released; apart from the version its code is unchanged.

The IS2L Dev Kit is the frame of version 1.0.6 without any content, for building and testing
plug-ins. Plug-in API 2, package schema `is2l-plugin/2` (`/1` packages still install).

### In the box

- Desktop program for Linux x64 (Windows and macOS build from source, untested) and an Android app.
- Built-in tools: Hex Editor, Files (with a Dev tools window), Dev Kit Decompiler (powered by Ghidra's
  SLEIGH/decompiler), Memory, Script console.
- The plug-in SDK, the native headers, the frozen specs in `docs/plugin-api`, the pack and signing tool, C#, Visual
  Basic and script examples.

### Changes since 0.0.2-beta

- Re-cut from the 1.0.6 sources: a Dev tools window in Files (manifest and plist values, zipalign, compare and make a
  patch); repacking or zipaligning an APK takes out its stale v1 signature files; `.deb` control archives are repacked
  in their own compression; Mach-O big-endian and PowerPC loading; memory snapshots with Write back on the phone;
  `debug.watch` can clear a watch and says why a debug call is unsupported; scripts get only the permissions the user
  allowed; the Decompiler finds the processor pack where the Plug-ins window installs it.
- Install Ghidra downloads into the Dev Kit's own data folder (`~/.is2l-dev-kit/tools`), downloads Ghidra only, and
  says which Java runtime it found or that a JDK 21 or newer is needed.
- `./build.sh plugin-pack` keeps `"schema": "is2l-plugin/2"`. Before, every package came out as `/1` and so skipped
  the `/2` install checks.
- `tools/FrameProof` updated for six built-in rows, API 2 and the new panel order, with checks for the `/2` install
  rules, the document dialogs and patch export, and the permission checks below: 110 checks. Each new check is run a
  second time with its fix planted out and must fail then.
- `IDocuments.PickAsync`, `IDocumentSaver.SaveAsAsync` and `IDocumentSaver.ExportPatchAsync` work in both heads. Before,
  the frame never set a picker, a save location or an exporter, so `PickAsync` always returned `null`, `SaveAsAsync`
  always answered `Cancelled` and `ExportPatchAsync` always `Refused`. The desktop uses the system's open and save
  dialogs; the phone uses the system picker (the pick is copied into the app's work folder), asks for a file name in
  the Files exports folder and then offers the file to share. The frame has three exporters, `ips`, `ups` and `bps`;
  a patch goes from the document's original bytes to its edited bytes, is written through a temporary file, and is
  never written over the document's own file. The SDK is unchanged.
- Permission checks the loader was missing: `IPluginContext2.Documents` is read-only without `documents.write` (every
  write, save, repack and patch export is refused), `ReadMemoryAsync` returns nothing to a `/2` package without
  `memory.read`, and `SendVerbAsync` refuses a verb whose permission was not granted before it is sent.
- The permissions dialog describes `documents.write` as "editing files you open (a backup is kept before a file is
  overwritten; Save as and patch export ask where to write)". Before, it said "you confirm the first save of each",
  but the frame does not ask before a save: `SaveAsync` writes over the file after keeping a backup copy, and
  `SaveAsAsync` and `ExportPatchAsync` show a save dialog.
- Version: the kit is 0.0.5-beta (window title, `--version`, Android display version); the frame stays 1.0.6. The
  Android version code stays 1.
- The About text names every built-in tool; the Files summary no longer says it re-signs packages.
- Documents brought in line with the code: API 2, schema `/2`, the six built-in rows, the permissions dialog, the
  data folder, the script language, what the frame implements of each frozen spec, key and signing wording. The
  core, video and view specs and headers no longer name other programs; the external-tool example uses a neutral
  name.
- Third-party notices: Android package list, zlib and the GCC runtime in the Windows decompiler library.

### Tested

- Release build from a clean clone of the release commit's code on 2026-12-17: `./build.sh sleigh linux`, `desktop
  linux-x64`, `example`, `proof` and `android`, each exit 0.
- `./build.sh proof`: 110 of 110 checks.
- Desktop (Linux x64), the packaged folder started on a virtual X display with an empty home folder:
  - `--version` reads "IS2L Dev Kit 0.0.5-beta: frame 1.0.6, plug-in API 2"; `--plugins-report`, `--add-plugin` and
    `--remove-plugin` exit 0.
  - The window opens into the frame. The hello-panel example's tab shows its text after it is added.
  - A test panel plug-in (`/2`, asking for `documents.read` and `documents.write`) got the permissions dialog; after
    Allow and a restart it got both permissions. It then called `PickAsync`, wrote three bytes, called `SaveAsAsync`
    and `ExportPatchAsync("ips")`. The system's open and save dialogs (GTK) appeared and were answered by typing a path.
    The picked file was left unchanged, the saved copy held exactly the three new bytes, and the IPS patch applied to
    the original gave the saved copy byte for byte. An unknown exporter was refused.
  - The Decompiler (in the first run of this build, before the document fixes, which did not touch it) loaded the library
    from `./build.sh sleigh` and decompiled a system program.
  - The document round trip and the Decompiler run above were made on this code while it was numbered 1.0.0. The
    0.0.5-beta package was checked with `--version`, `--plugins-report`, adding and removing the hello-panel example,
    and opening and closing the window.
- Android: APK built (debug-signed). Not installed or run on any device or emulator.
- Not tested: Windows, macOS, a physical screen, Wayland, the Android app at run time (so the phone's picker, file
  name question and share sheet), the decompiler library on any platform but Linux.

### Security

- Plug-in packages are checked against their SHA-256 list. Signatures are ECDSA P-256. The built-in trusted key
  (isleep2late, id `bc266c0b45a65c83`) is a public key; its private key is not in this repository or its history.
- Permissions record what the user agreed to; they are not a sandbox. The frame checks them on every call it serves,
  which keeps a well-behaved plug-in to what the user allowed; they do not contain a hostile in-process plug-in. The
  documents now say so wherever they describe a permission.
- Report security problems privately through the repository's GitHub security advisories (see SECURITY.md).

### Known limits

- The `contributes` parts formats, openers, analyzers, containers, exporters, views, sendTo, tools, languages and
  viewProfiles are reserved: checked at install, not acted on.
- `Has()` reports every frozen capability, wired or not. `/1` packages are not held to the `/2` install rules.
- The pack tool cannot write the per-platform `files` object of a `core` package.
- Some API names come from the application the frame was cut from (`Game`, `AddAutoMode`, kind `autopilot`). They are
  frozen in API 2.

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
