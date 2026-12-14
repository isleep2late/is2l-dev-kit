# `sdk/2`

`IPluginContext2 : IPluginContext` (build/Isleep2late.Plugins.Sdk/PluginContext2.cs). Every call that can block is
async with a `CancellationToken`; every surface carries an `Extensions` dictionary.

| member | meaning |
|---|---|
| `Capabilities` (`IHostCapabilities`) | what this host offers; `Has(cap)`, `VersionOf(name)`, `CoreNative` |
| `GrantedPermissions` | permissions the user granted (may be fewer than requested; revocable) |
| `SettingsStore` (`ISettingsStore`) | real per-plug-in settings with `Changed` |
| `Storage` (`IPluginStorage`) | per plug-in folder, and `FolderForFile(sha256)` for per-file analysis state (owner D4) |
| `DataFiles(type)` | readable app-private PATHS of installed data plug-ins of that `data.type`; data packages are unpacked to disk on every platform |
| `Core(system)` (`ICoreAccess`) | `View`, `Input`, `Memory`, `Saves`, `Debug`, `Video`, events `GameLoaded`, `StateLoaded`, `Reset`, `FrameTick`; null when no such system |
| `Documents` (`IDocuments`) | `doc/1` + `files/1` |
| `Re` (`IRe`) | `re/1` |
| `Process` (`IProcessLauncher`) | `process/1`; null off desktop or without `process.external` |
| `SendVerbAsync(verb, args, ct)` | the app control server, incl. `ext.*`; unknown verbs reply `unsupported` |
| `RegisterSystem(SystemSpec)` | `core` plug-ins only, effective next start |

`PluginContextExtensions.V2()` and `Has()` let an API 1 code path detect the v2 context.
