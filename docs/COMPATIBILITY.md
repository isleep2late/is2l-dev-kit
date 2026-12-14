# Compatibility with isleep2late Files 1.0.6

IS2L Dev Kit is the frame of isleep2late Files 1.0.6. A package built against the Dev Kit installs and loads in
isleep2late Files 1.0.6, and a package built for isleep2late Files 1.0.6 installs and loads in the Dev Kit, within
the limits listed under What differs.

## What is the same

| Thing | Value in both |
|---|---|
| Plug-in SDK | `Isleep2late.Plugins.Sdk` 1.0.0: the same `PluginApi.cs`, byte for byte |
| Plug-in API version | 1 |
| Frame version | 1.0.6 |
| Package | zip with `plugin.json`, schema `is2l-plugin/1`, extension `.is2lplug`, the same field rules, path rules and size caps |
| Signature | `plugin.sig`, schema `is2l-plugin-sig/1`, ECDSA P-256 with SHA-256 over `plugin.json` |
| Built-in trusted key | `isleep2late`, key id `bc266c0b45a65c83` |
| Update index | schema `is2l-plugin-index/1` |
| State file | `plugins/state.json`, schema `is2l-plugin-state/1` |
| Pack tool | the same `tools/plugins/pack.py` |
| Head names | `desktop`, `android` |
| Desktop panel toolkit | Avalonia 12.1.6 |

So one package, signed or not, is valid for both, and a key line in `trusted-keys.txt` means the same in both.

## What differs

| Thing | IS2L Dev Kit | isleep2late Files 1.0.6 |
|---|---|---|
| Executable | `is2l-dev-kit` | `isleep2late-Files` |
| Data folder (desktop) | `~/.is2l-dev-kit` | `~/.isleep2late` |
| Built-in plug-ins | `frame.plugins`, `hexeditor`, `files`, `re` (Dev Kit Decompiler), `memory` and `scripts` | its own, larger list |
| `replaces` | only `hexeditor` can be replaced | any of its built-ins that is not the frame |
| `part` packages | always refused (no parts) | accepted for the parts it declares |
| `IPluginContext.Game` and `ReadMemoryAsync` | the file open in the Hex Editor and its bytes | what that application has open |
| Scripts | `contributes.scripts` run from the Script console on the open documents or a registered core; `AddAutoMode` scripts listed, not run | run by that application |
| `data` packages | stored and listed; only `contributes.scripts` is read | read by the feature they replace |
| Assemblies a plug-in can share with the host | the SDK, Avalonia, the .NET libraries | those, and the further libraries that application carries |
| Command line | adds `--plugin-hide`, `--plugin-show`, `--plugin-show-all`, `--plugin-star`, `--plugin-unstar`, `--plugin-update`, `--plugin-only-signed`, `--version`, `--help` | `--add-plugin`, `--remove-plugin`, `--plugins-report`, `--plugin-move`, `--plugin-reset-order` |

The two keep separate data folders, so a plug-in installed in one is not installed in the other.

## Writing a plug-in that works in both

- Use only the SDK and Avalonia 12.1.6, both as compile-only references, and bring every other assembly you need
  inside the package.
- Do not use `replaces`, unless you replace `hexeditor`.
- Treat `context.Game` as "whatever the host has open, or `null`", and `ReadMemoryAsync` as "its bytes, or `null`".
  Do not depend on what `System`, `Title` and `Sha1` hold.
- Treat `context.Settings` as possibly empty.
- Say `"api": 1` and `"frame": "1.0.6"`.

## Names kept for compatibility

Some names in the API and the format come from isleep2late Files and cannot change without a new API or format
version: `IIs2lPlugin`, the namespace `Isleep2late.Plugins`, `PluginGame`, `IPluginContext.Game`, `AutoModeSpec`,
`IPluginContext.AddAutoMode`, `PanelSpec.System`, `ReadMemoryAsync`, the kind word `autopilot`, the schema names and
the `.is2lplug` extension. In the Dev Kit read `Game` as "what the host has open" and `AutoMode` as "script".

## When this stops being true

A later plug-in API version, a later frame version or a new package schema in either application ends the
two-way promise for packages that use it: a package that says `"api": 2` or a `frame` above 1.0.6 is refused by a
frame that is still at API 1 and 1.0.6.
