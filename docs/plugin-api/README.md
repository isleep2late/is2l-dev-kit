# is2l plug-in API, frozen 2026-12-13 (frame 1.0.6)

1.0.6 is the last framework update. Everything after it is a `.is2lplug`. This folder is the frozen contract the
1.0.6 host implements and every later plug-in builds against.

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
  API 1 plug-in never sees the difference. `PluginApi.Version` stays 1 until the L1 host implements `/2`, then becomes
  `PluginApi.Frozen` (2) in the same commit; that one-line change is the only SDK edit L1 makes.
