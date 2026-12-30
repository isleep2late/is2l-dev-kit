# is2l plug-in API, frozen 2026-12-13 (frame 1.0.6)

1.0.6 is the last framework update. Everything after it is a `.is2lplug`. This folder is the frozen contract the
1.0.6 host implements and every later plug-in builds against.

These files are the same specs isleep2late Files 1.0.6 carries. Paths such as `src/Services/...` in them name that
application's source; in this kit the frame is under `src/Frame`, the SDK under `build/Isleep2late.Plugins.Sdk` and
the C headers under `native/include`. What the bare frame of this kit really does with each part is listed under
[What this frame implements](#what-this-frame-implements) at the end of this page.

| spec | file | SDK / header |
|---|---|---|
| manifest `is2l-plugin/2` + contributes + permissions | manifest-2.md | `Caps`, `Kinds`, `DataTypes`, `Contributes`, `Permissions`, `PluginApi.SchemaV2` |
| `sdk/2` | sdk-2.md | `IPluginContext2` and the interfaces it returns |
| `core/1` | core-1.md | `native/include/is2l_core.h`, `ICoreAccess`, `SystemSpec` |
| `view/1` | view-1.md | `native/include/is2l_view.h`, `IViewHook`, `ViewVerbs` |
| `video/1` | video-1.md | `native/include/is2l_video.h`, `IVideoTap` |
| `script/1` | script-1.md | `ScriptEvents`, `ViewVerbs` |
| `re/1` | re-1.md | `native/include/is2l_sleigh.h`, `IRe`, `ReCaps`, `ReLimits` |
| `doc/1` | doc-1.md | `IDocument`, `IByteBuffer`, `IAnnotations`, `IUndoStack`, `IDocumentSaver` |
| `files/1` | files-1.md | `IFileTypeRegistry`, `IByteSource`, `VirtualPath`, `IContainer` |
| `debug/1` | debug-1.md | `DebugVerbs`, `IDebugHook`, `IS2L_DEBUG_*` ops |

## Versioning rules (every interface)

- Capabilities are independent strings `name/major[.minor]` or `name/major.feature`. The frozen list is `Caps.Frozen`:
  `sdk/2 doc/1 files/1 view/1 video/1 core/1 core/1.native data/1 script/1 re/1 process/1 debug/1`.
- A minor bump adds optional fields or verbs only. There are no major bumps after 1.0.6.
- `Capability.Satisfies`: same name, same feature, same major, offered minor >= required minor.
- The host reports what it offers in `IPluginContext2.Capabilities`. Plug-ins feature-detect with `context.Has(cap)`;
  they never compare app versions. `requires.capabilities` lists what a plug-in needs; a missing one refuses the
  install with the names of the missing capabilities.
- Unknown manifest keys and unknown `contributes` keys are ignored with a warning. An unknown verb replies
  `unsupported` (`VerbReply.NotSupported`). An unknown kind is refused with "needs a newer host", never a crash.
- Escape hatches: `ext.<vendor>.<name>` verbs on the app control server (`PluginApi.ExtVerbPrefix`), and an
  `extensions` object on the manifest and every manifest object, `Extensions` dictionaries on the SDK.
- File-map platform keys are an open set; an unknown RID is ignored.
- Every plug-in kind, `core` included, takes effect at the next start (owner D7).
- `IPluginContext` (API 1) is unchanged. A 1.0.6 host passes an object that also implements `IPluginContext2`; an
  API 1 plug-in never sees the difference. `PluginApi.Version` is `PluginApi.Frozen` (2): a 1.0.6 host reports API 2
  and accepts packages that say `"api": 1` or `"api": 2`.

## What this frame implements

The SDK types, the manifest checks and the install rules are complete. Several frozen parts are declared and checked
but not acted on by this frame (nor, at the time of writing, by isleep2late Files 1.0.6); in Dev Kit 0.0.5-beta they are
reserved. Write plug-ins with this in
mind:

| Part | What the frame does today |
|---|---|
| `contributes.scripts` | listed in the Script console and run there (see script-1.md) |
| `contributes.systems`, `contributes.cores` | read into the list of systems; the kit runs no core itself |
| `contributes.formats`, `openers`, `analyzers`, `containers`, `exporters`, `views`, `sendTo`, `languages`, `viewProfiles`, `tools` | checked at install (shape, and `tools` needs `process.external`), stored, and otherwise not used: no format is added to the file-type registry and no `entry` class is created. The frame's own exporters are `ips`, `ups` and `bps` |
| unknown `contributes` keys and unknown top-level keys | ignored; no warning is shown |
| an unknown `kind` | refused with "the kind must be panel, part, autopilot, data or core" |
| `Capabilities` / `context.Has(...)` | reports every capability in `Caps.Frozen` (`core/1.native` only where the build allows native code, `process/1` only on the desktop), whether or not the surface behind it is wired, plus `host/1`, `view/1.1`, `panel/1`, `panel/1.1` and `panel/1.2` |
| `view/1.1` (additive) | panel placement. A panel plug-in that `replaces` a built-in row takes that row's place (tab, order key, star, hidden state); a panel whose manifest has `extensions."view.place".after` naming a row id sits right after that row. `view/1` stays the version `VersionOf("view")` reports. Hosts without `view/1.1` ignore the key |
| `IPluginContext2.Documents` | the documents opened through **Files**; throws `NotSupportedException` without the `documents.read` permission. Without `documents.write` it is a read-only view: documents report `ReadOnly`, buffer writes, undo and note export throw `UnauthorizedAccessException`, and `SaveAsync`, `SaveAsAsync`, `RepackAsync` and `ExportPatchAsync` answer `Refused`. `PickAsync` shows the system's file picker and opens the pick (`null` when nothing is picked); `SaveAsAsync` asks where to save; `ExportPatchAsync` takes `ips`, `ups` or `bps`, asks where to write the patch, and refuses the document's own file as the target |
| `IPluginContext2.Re` | throws `NotSupportedException` in this kit: the Decompiler panel uses the library itself, plug-ins cannot reach it yet |
| `IPluginContext2.Core(system)` | `null` until a core host plug-in registers that system with `KitCores.Register` |
| `IPluginContext2.SendVerbAsync` | the kit has no app control server, so every verb answers `unsupported`, except that a verb whose permission was not granted (for example `peek` without `memory.read`, `debug.*` without `debug`, `view.*` without `view.control`) is answered `permission <name> not granted` first |
| `IPluginContext.ReadMemoryAsync` | for a `/2` package, `null` unless `memory.read` was granted; `/1` packages are not checked |
| `IPluginContext2.DataFiles(type)` | the calling plug-in's own unpacked files, not other plug-ins'. The type is read from `extensions.data.type`; without it a `data` package gets all its files for any type except `patch`, and other kinds get none |
| `IPluginContext2.Process` | desktop only, with `process.external` granted; every launch is shown and confirmed |
| install checks of `/2` (`requires`, native code needs a trusted signature, `process.external` only on desktop) | applied to `is2l-plugin/2` manifests only; an `is2l-plugin/1` manifest skips them |
