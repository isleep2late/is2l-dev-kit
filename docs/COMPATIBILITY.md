# Compatibility with isleep2late Files 1.0.6

IS2L Dev Kit is the frame of isleep2late Files 1.0.6. A package built against the Dev Kit installs and loads in
isleep2late Files 1.0.6, and a package built for isleep2late Files 1.0.6 installs and loads in the Dev Kit, within
the limits listed under What differs.

## What is the same

| Thing | Value in both |
|---|---|
| Plug-in SDK | `Isleep2late.Plugins.Sdk` 1.0.0: the same six source files, byte for byte |
| Plug-in API version | 2 (packages that say `"api": 1` are accepted too) |
| Frame version | 1.0.6 |
| Frozen specs | `docs/plugin-api` (manifest `/2`, `sdk/2`, `core/1`, `view/1`, `video/1`, `script/1`, `re/1`, `doc/1`, `files/1`, `debug/1`) |
| Permissions and the permissions dialog | the same list, the same rules (`native` needs a trusted signature, `process.external` is desktop only and confirmed per launch) |
| Package | zip with `plugin.json`, schema `is2l-plugin/1` or `is2l-plugin/2`, extension `.is2lplug`, the same field rules, path rules and size caps |
| Signature | `plugin.sig`, schema `is2l-plugin-sig/1`, ECDSA P-256 with SHA-256 over `plugin.json` |
| Built-in trusted key | `isleep2late`, key id `bc266c0b45a65c83` |
| Update index | schema `is2l-plugin-index/1` |
| State file | `plugins/state.json`, schema `is2l-plugin-state/1` |
| Pack tool | the same `tools/plugins/pack.py` |
| Head names | `desktop`, `android`, and `ios` for iPhone and iPad (the Dev Kit's iOS head runs in the iPhone simulator and compiles, unsigned, for devices; not run on a device; not published) |
| Desktop panel toolkit | Avalonia 12.1.6 |

So one package, signed or not, is valid for both, and a key line in `trusted-keys.txt` means the same in both.

The frame version (1.0.6, `PluginApi.FrozenFrame`) is not the product version. The Dev Kit's own release number
(0.0.5-beta today, shown in the window title) and the isleep2late Files release number can change without the frame
changing: a package's `"frame"` field is compared with the frame version only, so a package that says `"frame":
"1.0.6"` keeps installing whatever either product's release number says. The version shown for a built-in tool on
the Plug-ins page is the product version it ships in.

## What differs

| Thing | IS2L Dev Kit | isleep2late Files 1.0.6 |
|---|---|---|
| Executable | `is2l-dev-kit` | `isleep2late-Files` |
| Data folder (desktop) | `~/.is2l-dev-kit` | `~/.isleep2late` |
| Built-in plug-ins | `frame.plugins`, `hexeditor`, `files`, `re` (Dev Kit Decompiler), `memory` and `scripts` | its own, larger list |
| `replaces` | `hexeditor`, `files`, `re`, `memory` or `scripts` | any of its built-ins that is not the frame |
| `part` packages | always refused (no parts) | accepted for the parts it declares |
| `IPluginContext.Game` and `ReadMemoryAsync` | the file open in the Hex Editor and its bytes | what that application has open |
| `IPluginContext2` surfaces | `Documents` (the documents opened through Files, read-only without `documents.write`; picking, Save as and IPS/UPS/BPS patch export ask the user), `Core` (cores a core host plug-in registered), `Process`; `Re` and `SendVerbAsync` are not wired (a verb without its permission is refused first) | what that application wires; see the list in [plugin-api/README.md](plugin-api/README.md#what-this-frame-implements) |
| Scripts | `contributes.scripts` run from the Script console on the open documents or a registered core; `AddAutoMode` scripts listed, not run | run by that application |
| `data` packages | stored and listed; `contributes.scripts`, `systems` and `cores` are read | read by the feature they replace |
| Assemblies a plug-in can share with the host | the SDK, Avalonia, the .NET libraries | those, and the further libraries that application carries |
| Command line | adds `--plugin-hide`, `--plugin-show`, `--plugin-show-all`, `--plugin-star`, `--plugin-unstar`, `--plugin-update`, `--plugin-only-signed`, `--version`, `--help`; has no `--plugin-allow` or `--plugin-withdraw` (permissions are answered in the dialog only) | `--add-plugin`, `--remove-plugin`, `--plugins-report`, `--plugin-move`, `--plugin-reset-order`, `--plugin-allow`, `--plugin-withdraw` |

The two keep separate data folders, so a plug-in installed in one is not installed in the other.

## Writing a plug-in that works in both

- Use only the SDK and Avalonia 12.1.6, both as compile-only references, and bring every other assembly you need
  inside the package.
- Do not use `replaces`, unless you replace `hexeditor`, `re` or `memory`, the built-in tools both applications have.
- Treat `context.Game` as "whatever the host has open, or `null`", and `ReadMemoryAsync` as "its bytes, or `null`".
  Do not depend on what `System`, `Title` and `Sha1` hold.
- Treat `context.Settings` as possibly empty.
- Say `"frame": "1.0.6"`, and `"api": 1` with `is2l-plugin/1` or `"api": 2` with `is2l-plugin/2`.
- Use the kind `autopilot` for a package of auto-pilot modes or scripts. In isleep2late Files such a package can
  replace one of its auto-pilot mode rows (`"replaces": "mode.<name>"`), which a `panel` package cannot; in the Dev
  Kit it is listed under Scripts.
- Expect `NotSupportedException` or `null` from `IPluginContext2` members the host has not wired, even when
  `context.Has(...)` says the capability is offered.

## Names kept for compatibility

Some names in the API and the format come from isleep2late Files and cannot change without a new API or format
version: `IIs2lPlugin`, the namespace `Isleep2late.Plugins`, `PluginGame`, `IPluginContext.Game`, `AutoModeSpec`,
`IPluginContext.AddAutoMode`, `PanelSpec.System`, `ReadMemoryAsync`, the kind word `autopilot`, the schema names and
the `.is2lplug` extension. In the Dev Kit read `Game` as "what the host has open" and `AutoMode` as "script".

## When this stops being true

A later plug-in API version, a later frame version or a new package schema in either application ends the
two-way promise for packages that use it: a package that says `"api": 3` or a `frame` above 1.0.6 is refused by a
1.0.6 frame, which offers API 2. 1.0.6 is meant to be the last frame version; later features come as plug-ins.
