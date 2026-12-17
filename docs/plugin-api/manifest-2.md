# Manifest `is2l-plugin/2`

`plugin.json`, schema `is2l-plugin/2`, `api: 2`, `frame: "1.0.6"`. The host keeps reading `is2l-plugin/1` unchanged.

Kinds (closed list, `Kinds.Frozen`): `panel`, `part`, `autopilot`, `data`, `core`. `data.type` is an open string; the
known ones are `view-profile`, `patch`, `format`, `sleigh-language` and one more inherited from the application the
frame was cut from (`DataTypes.Known`). `contributes` and
`permissions` are valid on every kind.

```json
{
  "schema": "is2l-plugin/2",
  "id": "org.example.elfview", "name": "ELF viewer", "version": "1.0.0",
  "kind": "panel", "api": 2, "frame": "1.0.6",
  "heads": ["desktop", "android", "ios"],
  "requires": { "capabilities": ["sdk/2", "doc/1", "re/1"] },
  "files": { "any": [], "linux-x64": [], "android-arm64-v8a": [] },
  "contributes": {
    "formats":   [{ "id": "elf", "name": "ELF executable", "extensions": [".elf", ".so", ".o", ""],
                    "mime": ["application/x-elf"], "magic": [{ "offset": 0, "hex": "7F454C46" }],
                    "container": false, "priority": 50 }],
    "openers":   [{ "format": "elf", "role": "viewer|analyser|loader|exporter", "entry": "ElfView" }],
    "analyzers": [{ "format": "elf", "entry": "ElfStructure", "produces": ["structure", "symbols", "sections"] }],
    "containers":[{ "format": "apk", "entry": "ZipContainer", "repack": true }],
    "exporters": [{ "id": "ips", "name": "IPS patch", "entry": "IpsWriter", "accepts": "diff" }],
    "views":     [{ "id": "disasm", "name": "Disassembly", "consumes": ["code-regions"], "entry": "DisasmPanel" }],
    "sendTo":    [{ "label": "Open in Hex Editor", "accepts": "*" }],
    "systems":   [{ "id": "x", "name": "...", "extensions": [".x"], "screens": 1, "controls": {} }],
    "cores":     [{ "system": "x", "bridge": "is2l-core/1" }],
    "viewProfiles": [{ "programId": "...", "buildId": "...", "file": "profiles/x.json" }],
    "languages": [{ "id": "ARM:LE:32:v5t", "sla": "...", "pspec": "...", "cspec": "...", "ldefs": "..." }],
    "scripts":   [{ "id": "org.example.orbit", "title": "Orbit", "path": "orbit.json" }],
    "tools":     [{ "id": "external-decompiler", "name": "Open in an external decompiler", "accepts": ["elf", "pe"], "entry": "ExternalTool" }]
  },
  "permissions": ["documents.read", "process.external"],
  "extensions": {}
}
```

The example shows every key at once; it is not an installable package (it names no assembly and lists no files).

The `contributes` keys are frozen in `Contributes.Frozen`. A `scripts` entry is `{"id", "title", "path"}` or a path
string; the events a script answers are in the `on` object of the script file itself (script-1.md). `tools` declares `IExternalTool` entries (external-program
bridges such as Ghidra); running one needs `process.external`.

## Validation

Plain-language errors, PluginManifest.cs style: extensions start with "." or are ""; magic hex has even length, at most
64 bytes, offset under 64 KiB; priority 0-100; file hashes SHA-256; caps unchanged (1 MiB manifest, 256 MiB per file,
768 MiB total).

## Permissions (`Permissions.Frozen`)

| permission | grants | rule |
|---|---|---|
| `documents.read` | `IPluginContext2.Documents`: the documents opened through the frame, read-only | without `documents.write` every write, save and patch export through that object is refused |
| `documents.write` | the same object with editing, saving and patch export | `SaveAsAsync` and `ExportPatchAsync` ask the user where to write |
| `files.pick` | `IDocuments.PickAsync`: the OS picker, and the file the user picks is opened as a document | a consent label: `PickAsync` itself needs `documents.read` |
| `files.workspace` | the plug-in's own folder and `Storage` | |
| `process.external` | launch external tools (`process/1`) | desktop only; the full command is shown and confirmed on every launch (owner D2); no shell; off on iOS/Android |
| `native` | ship and load native code | trusted signature REQUIRED (owner D6); refused on iOS; refused where `core/1.native` is off |
| `memory.read` / `memory.write` | core memory; `memory.read` also gates `IPluginContext.ReadMemoryAsync` for `/2` packages | |
| `input.inject` | inject input into the running core | |
| `video.tap` | per-screen buffers/depth, composites | |
| `view.control` | `view.*` verbs | |
| `saves.read` | read/export saves | |
| `debug` | `debug.*` verbs and events | |
| `network` | reserved name; granted to nothing in 1.0.6 | |

Shown at install, revocable in plug-in settings. Unsigned plug-ins asking for `documents.write` or `process.external`
get an extra warning (`Permissions.WarnUnsigned`); unsigned `native` is refused (`Permissions.NeedSignature`).
Unsigned data plug-ins are allowed (owner D6). Managed plug-ins run in-process: this is consent and capability, not an
OS sandbox. A permission decides what the frame hands a plug-in through the SDK; it does not stop the plug-in's own code.
A panel plug-in that is not granted `documents.read` can still open any file with `System.IO`, and one that is not granted
`memory.read` can still reach the frame's objects in the same process. The checks keep an honest plug-in to what the user
allowed; they do not contain a hostile one. `script/1` scripts are different: they are data that the frame runs, so the
permissions do bind them. Plug-ins never get signing keys. The frame never executes opened content.
