# The `.is2lplug` package format

This is the format as the frame's code reads it (`src/Frame/Plugins/PluginManifest.cs`, `PluginStore.cs`,
`PluginSignature.cs`, `PluginUpdates.cs`) and as the pack tool writes it (`tools/plugins/pack.py`). It is the same
format isleep2late Files 1.0.6 uses.

## The container

A `.is2lplug` file is a zip archive:

- `plugin.json` at the top level: the manifest. Required. At most 1 MiB.
- `plugin.sig` at the top level: the signature. Optional. At most 64 KiB.
- every file the manifest lists under `files`, at the path it lists.

Rules for the archive:

- Every entry other than `plugin.json`, `plugin.sig` and empty folder entries must be listed in `files`. An unlisted
  entry is refused.
- Every listed file must be in the archive, under exactly the listed path (compared case-sensitively).
- Entry names use `/`.
- The pack tool writes the entries with Deflate. The frame reads whatever its zip reader (.NET
  `System.IO.Compression`) can read.
- The frame does not look at the file name when it installs through **+ Add** or `--add-plugin`. Only the form
  `is2l-dev-kit <file>` requires the name to end with `.is2lplug` (in any letter case).

## Size caps

| What | Cap |
|---|---|
| `plugin.json` | 1 MiB |
| `plugin.sig` | 64 KiB |
| one file | 256 MiB |
| all files together | 768 MiB |
| entries of `files` | 4000 |

The caps count the bytes that really come out of the archive, not only the sizes the archive declares.

## `plugin.json`

A JSON object, UTF-8. The example's, after packing:

```json
{
  "schema": "is2l-plugin/1",
  "id": "example.hello-panel",
  "name": "Hello panel (example)",
  "version": "1.0.0",
  "kind": "panel",
  "api": 1,
  "frame": "1.0.6",
  "heads": ["desktop"],
  "assembly": "HelloPanel.dll",
  "author": "isleep2late",
  "summary": "An example panel plug-in: a tab that reads the first bytes of what the host has open.",
  "files": [
    { "path": "HelloPanel.dll", "sha256": "<64 hex digits>" }
  ]
}
```

| Field | Type | Required | Rules |
|---|---|---|---|
| `schema` | string | yes | `is2l-plugin/1` or `is2l-plugin/2`. The pack tool keeps `is2l-plugin/2` when your manifest says it and writes `is2l-plugin/1` otherwise. The `/2` fields and rules are in [plugin-api/manifest-2.md](plugin-api/manifest-2.md) |
| `id` | string | yes | 1 to 80 characters of `a-z`, `0-9`, `-`, `.`, `_`; starts and ends with a letter or digit; not a Windows device name (`con`, `prn`, `aux`, `nul`, `conin$`, `conout$`, `com0`..`com9`, `lpt0`..`lpt9`, also when followed by a dot and more); not one of `tab`, `paneltab`, `section`, `fold`, which the frame keeps for its panel order. The id of a built-in plug-in can be used only together with `replaces` |
| `name` | string | yes | not blank. Shown in the Plug-ins window |
| `version` | string | yes | two to four groups of 1 to 9 digits joined by dots: `1.0`, `1.2.3`, `1.2.3.4`. Digits and dots only, at most 40 characters. `1.2` and `1.2.0` are the same version |
| `kind` | string | yes | `panel`, `part`, `autopilot`, `data` or `core` (see Kinds); `core` needs `is2l-plugin/2`. Letter case and hyphens are ignored, so `auto-pilot` is read as `autopilot` |
| `api` | whole number | no, default 1 (2 for `is2l-plugin/2`) | the plug-in API version the plug-in needs; 1 or higher, and 2 or higher for `is2l-plugin/2`. A package that needs a higher API than the frame offers (2) is refused |
| `frame` | string | no, default `"1.0.6"` | the oldest frame version the plug-in runs on, a number like `1.0.6`. A package that needs a newer frame than the running one is refused |
| `heads` | array of strings | no | `"desktop"`, `"android"` or both; isleep2late Files also has the head `"ios"` for iPhone and iPad, where a package that names only `"android"` is not loaded. Empty or missing means every head. A package that does not name the running head still installs (the install answer is the usual one) and is not loaded: the Plug-ins window lists it as "not for this device", and its `plugin` line in `--plugins-report` ends with `not for this device` and has no `panel` line |
| `assembly` | string | for `panel` and `part` | the path, as listed in `files`, of the assembly to load |
| `assemblies` | object | no; `panel` only | one assembly per head instead of `assembly`, such as `{"desktop": "MyPanel.dll", "android": "MyPanelPhone.dll"}`; the keys are `desktop`, `android` and `ios`; each must be listed in `files`, and every head the package names needs one (a package that names no `heads` needs one for `desktop` and `android`). On iOS a panel built with the phone toolkit is not refused as built for another app, but iOS cannot run code from a package (UseInterpreter is off), so an `ios` file is for a build compiled into the app |
| `part` | string | for `part` | the name of the assembly the part replaces |
| `replaces` | string | for `part`; optional otherwise | the id of the built-in plug-in this one takes the place of (see `replaces`) |
| `author` | string | no | free text |
| `summary` | string | no | free text, shown under the name |
| `files` | array of objects | see Kinds | each entry is `{ "path": "...", "sha256": "..." }`. `sha256` is the file's SHA-256 as 64 hex digits (either case). No path twice, compared without case. At most 4000 entries. In `is2l-plugin/2` it may instead be an object of such lists keyed by platform: `"any"` or a runtime id such as `linux-x64`; files under a runtime id are native files and need the `native` permission. The pack tool writes only the plain list (see The pack tool) |
| `requires`, `permissions`, `contributes`, `extensions` | | no | the `/2` fields: see [plugin-api/manifest-2.md](plugin-api/manifest-2.md). The frame reads them in either schema, but the `/2` install checks (below) run only for `is2l-plugin/2` |

Fields the frame does not know are ignored. A field of the wrong JSON type is treated as missing, except `api`, which
is refused when it is not a whole number.

## Paths in `files`

A path is refused when any of this holds:

- it is empty, longer than 240 characters, or starts with `/`;
- it contains a backslash or a colon;
- a part between slashes is empty, is `.` or `..`, starts with a space, or ends with a dot or a space;
- a part is a Windows device name (the list under `id`), with or without an extension;
- a part contains a control character or one of `< > " | ? *`;
- the whole path is `plugin.json`, `plugin.sig` or `.remove` (in any letter case): those are the frame's own names.

After unpacking, the frame also checks that the files on disk are exactly the files listed, which refuses a package
whose two paths fall on one file on a system that ignores letter case.

## Kinds

| `kind` | What it carries | Must have | In the Dev Kit |
|---|---|---|---|
| `panel` | a .NET assembly with a class implementing `IIs2lPlugin` | `assembly`, listed in `files` | loaded at the next start; its panels become tabs |
| `part` | a newer copy of an assembly the host is built on | `part`, `assembly`, `replaces` | always refused: the Dev Kit declares no parts, so there is nothing to replace |
| `autopilot` | script files | at least one file | installs, is listed under "Scripts"; the entries of `contributes.scripts` are run from the Script console |
| `data` | content files for a host feature | at least one file | installs, is listed under "Content"; the Dev Kit reads `contributes.scripts` (Script console), `contributes.systems` and `contributes.cores`, and nothing else in it; a `sleigh-language` pack is read by the Decompiler only from the folders listed in BUILDING.md |
| `core` | a native core: platform files, `contributes.systems` and `contributes.cores` | `is2l-plugin/2`, at least one file, one `contributes.cores` entry, the `native` permission when it ships native files, a trusted signature | installs and its systems are listed; the kit runs no core itself, so nothing starts it until a core host plug-in registers it |

## Versions

- A package whose id and version are already installed is refused ("already installed").
- A package older than the installed copy of the same id is refused. To go back, remove the plug-in and add the older
  package.
- A newer version is unpacked beside the old one (`installed/<id>/<version>/`) and becomes the one in use. The older
  folders stay on disk until the plug-in is removed.
- `api` and `frame` are checked as described in the table. The Dev Kit's frame version is 1.0.6 and its API is 2.

## `replaces`

`replaces` names a built-in plug-in, and the package takes its place. The rules:

- the name must be the id of a built-in of the running host, of the same kind as the package;
- the frame itself cannot be replaced;
- when two installed plug-ins replace the same built-in, one signed by a trusted key wins over one that is not, then
  the newer version; the other is listed as "Not used".

The Dev Kit has six built-ins: `frame.plugins` (the frame, cannot be replaced) and five tools of kind `panel`:
`hexeditor`, `files`, `re` (Dev Kit Decompiler), `memory` and `scripts` (Script console). So in the Dev Kit a
replacement is a `panel` package that names one of those five in `replaces`: once it has loaded, after a restart, the
built-in tab leaves and the plug-in's panels are shown; **Back to built-in** removes the replacement. Only the
replacement of `hexeditor` has been tried at run time (first snapshot). A package that replaces any other id is refused
with "which is not a built-in plug-in". That includes replacements made for built-ins of isleep2late Files that the
Dev Kit does not have.

## What the frame checks on install, and when it refuses

The frame writes nothing until every check has passed, and it says why it refused. In order:

1. The file is a zip with `plugin.json` at the top level, within the size cap, and the manifest is valid.
2. `plugin.sig`, if present, is within its cap and its signature matches `plugin.json`. A signature that does not
   match is always refused.
3. With "Only signed plug-ins" on: the package is signed by a trusted key.
4. If a version of this plug-in is installed signed, by a trusted key or by a key this frame does not trust: the new
   one is signed by the same key. The same holds for another plug-in that replaces the same built-in as an installed,
   trusted-signed one.
5. No newer version of the plug-in is installed.
6. For an `is2l-plugin/2` manifest: every capability in `requires` is offered; a package that ships native code is
   signed by a trusted key and this build allows native code; `process.external` is asked for on the desktop only.
7. The `api` and `frame` the package needs are offered.
8. The rules for built-in ids and `replaces`.
9. No unlisted entry; no file over a cap.
10. This exact version is not installed yet.
11. Each file is unpacked into a hidden staging folder, capped as it is written, and its SHA-256 is compared with the
    manifest.
12. The files on disk are exactly the files listed.

Only then the staging folder is renamed to `installed/<id>/<version>/`, with the package's `plugin.json` and
`plugin.sig` copied in unchanged. A package that lists `permissions` is then held until the user answers the
permissions dialog (see [SECURITY-MODEL.md](SECURITY-MODEL.md)).

The hashes are checked when the package is installed. They are not checked again each time the plug-in loads.

## The pack tool

```bash
./build.sh plugin-pack <folder> [<out.is2lplug>] [--sign <p256 key.pem>]
```

- `<folder>` holds your `plugin.json` (without `files`) and the files to pack.
- The tool sets `schema`, checks `id` and `version`, lists every other file with its SHA-256 as `files`, and writes
  the archive. It replaces any `files` list already in the manifest.
- Files and folders whose name starts with a dot are left out. `plugin.json` and `plugin.sig` in the folder are not
  listed.
- A file whose name the frame would refuse stops the tool with that file's name.
- Without `<out>` the package is written to the folder you called the tool from, as `<id>-<version>.is2lplug`. When
  `<out>` is a folder, the package goes there under that name. The output cannot be inside the folder being packed.
- Paths are taken from the folder you call it from.
- The tool always writes `files` as one plain list. It cannot yet write the per-platform `files` object of
  `is2l-plugin/2`, so a package whose native files must be keyed by platform cannot be made with it.
- The tool does not check `kind`, `assembly` or the other fields; the frame does, at install. It also packs the four
  ids the frame keeps for itself (`tab`, `paneltab`, `section`, `fold`) without complaint; the frame refuses them at
  install.
- Packing the same folder twice gives two different files (the archive stores the time of packing), so a package's
  SHA-256 and size belong to one packed file, not to its contents.

The tool writes `plugin.json` into the archive in its own layout (two-space indent, a trailing newline). A signature
is made over exactly those bytes.

## The signature file, `plugin.sig`

A package may carry `plugin.sig`: an ECDSA signature, on the curve P-256 with SHA-256, over the exact bytes of
`plugin.json` as they are in the archive. Because `plugin.json` lists the SHA-256 of every file, the one signature
covers the whole package.

`plugin.sig` is a JSON object:

```json
{
  "schema": "is2l-plugin-sig/1",
  "alg": "ecdsa-p256-sha256",
  "key": "<16 hex digits>",
  "publicKey": "<base64 of the public key>",
  "sig": "<base64 of the signature>"
}
```

| Field | Rules |
|---|---|
| `schema` | exactly `is2l-plugin-sig/1` |
| `alg` | exactly `ecdsa-p256-sha256` |
| `publicKey` | the signer's public key: base64 of its DER `SubjectPublicKeyInfo`. It must be a P-256 key |
| `sig` | base64 of the signature in DER form (the ASN.1 sequence of `r` and `s`, as `openssl dgst -sha256 -sign` writes it) |
| `key` | optional: the key id. When present it must equal the id computed from `publicKey` |

The **key id** is the first 16 hex digits of the SHA-256 of the DER public key.

What the frame says about a package:

| State | Text in the list | Installs? |
|---|---|---|
| no `plugin.sig` | "Not signed: who made it is not checked." | yes, unless "Only signed plug-ins" is on |
| valid signature, key not trusted | "Signed with key `<id>`, which this app does not trust: who made it is not checked." | yes, unless "Only signed plug-ins" is on |
| valid signature, key trusted | "Signed by `<name>` (key `<id>`)." for a key built into the frame; "Signed by `<name>` (key `<id>`, trusted by you)." for a key from your `trusted-keys.txt` | yes |
| signature does not match, or `plugin.sig` cannot be read | "Bad signature: ..." | never |

### Trusted keys

A key is trusted when it is

- built into the frame. The Dev Kit has one built-in key, the same one isleep2late Files 1.0.6 has: name
  `isleep2late`, key id `bc266c0b45a65c83`; or
- a line of `plugins/trusted-keys.txt` in the data folder.

`trusted-keys.txt` is a UTF-8 text file. Each line is `<name> <base64 public key>`: the name may contain spaces, and
the key is everything after the last space or tab. Empty lines and lines starting with `#` are ignored. A line that is
not a name and a P-256 public key is reported in the Plug-ins window and otherwise ignored. The file is read each time
the plug-in list is read, so a new line counts without a restart.

There is no revocation list. To stop trusting a key of your own, delete its line.

### Signing your packages

Make a key once, and keep it outside every repository and outside the folder you pack:

```bash
openssl ecparam -name prime256v1 -genkey -noout -out ~/keys/my-plugin-key.pem
```

Print the public line that your users add to their `trusted-keys.txt`:

```bash
./build.sh plugin-pack --trust-line ~/keys/my-plugin-key.pem "My name"
```

It prints one line, `My name <base64 public key>`, and the key id.

Pack and sign:

```bash
./build.sh plugin-pack <folder> <out.is2lplug> --sign ~/keys/my-plugin-key.pem
```

The tool refuses a key file that lies inside the folder being packed.

Once a plug-in is installed signed, every later version of it must be signed by the same key. This holds whether or
not the user trusts your key, so a stranger cannot "update" your plug-in with a package of their own. If you lose the
key, your users must remove the plug-in before they can add a version signed with a new one.

## The update index

The frame can read an index of packages from an HTTPS address you set. There is no default address.

The address is the first line of `plugins/index.url` in the data folder (the **Use** button next to the address box
in the Plug-ins window writes it). It must start with `https://`.

The index is a JSON document of at most 4 MiB:

```json
{
  "schema": "is2l-plugin-index/1",
  "plugins": [
    {
      "id": "example.hello-panel",
      "name": "Hello panel (example)",
      "version": "1.1.0",
      "url": "https://example.org/example.hello-panel-1.1.0.is2lplug",
      "sha256": "<64 hex digits>",
      "size": 12345,
      "summary": "..."
    }
  ]
}
```

| Field | Rules |
|---|---|
| `schema` | exactly `is2l-plugin-index/1` |
| `plugins` | an array; each entry describes one package |
| `id` | a valid plug-in id |
| `version` | a valid version, as in `plugin.json` |
| `url` | the package's address; must be `https://` |
| `sha256` | the SHA-256 of the package file, 64 hex digits. Take it and `size` from the exact file you upload; packing again gives a different file |
| `size` | the package file's size in bytes; more than 0 and at most 768 MiB |
| `name`, `summary` | optional text; `name` defaults to the id |

An entry that breaks a rule is left out and named in the status line. For each id the frame takes the newest entry
and offers it when it is newer than the installed copy, or when the plug-in is not installed.

A download must have exactly the stated size and SHA-256, and the package inside must be the id and version the
index named. Then it goes through the same install checks as a file you add by hand, signature included. A download
that is redirected to an address that is not HTTPS is dropped.

## Where things are stored

On the desktop the data folder is `.is2l-dev-kit` in your home folder (your user profile folder on Windows).

```
~/.is2l-dev-kit/
  plugins/
    installed/<id>/<version>/     one folder per installed version: the files, plugin.json, plugin.sig
    data/<id>/                    the plug-in's own data folder (IPluginContext.DataFolder)
      settings.json               what it saved through IPluginContext2.SettingsStore
      storage/                    IPluginContext2.Storage
    state.json                    hidden plug-ins, favourites, panel order
    consent.json                  your answers in the permissions dialog
    trusted-keys.txt              the keys you trust (you create it)
    index.url                     the update index address (when set)
    only-signed                   present while "Only signed plug-ins" is on
    loading                       present only while a plug-in is being loaded (the start guard)
  hexeditor/work/                 the Hex Editor's working copies
  hexeditor/backups/              the Hex Editor's backups
  documents/                      Files: working copies (work/) and notes (annotations/)
  files/exports/                  what Files exports
  re/notes/, re/listings/, re/patches/   the Decompiler's notes, listings and patches
  memory/exports/, memory/snapshots/     the Memory panel's exports and snapshots
  tools/                          Ghidra, after **Install Ghidra…** in the Decompiler
  start-failure.log               written when the window fails to start
```

- Removing a plug-in deletes `installed/<id>` with all its versions. When a file there is still in use by the running
  program, the folder is marked with a `.remove` file and deleted at the next start. `data/<id>` is not deleted.
- Folders inside `installed/` whose name starts with a dot are leftovers of an interrupted install and are deleted
  when the list is read.
- An installed folder whose name does not match the id and version in its `plugin.json` is not used and is reported.

## `state.json`

`plugins/state.json` holds what the user chose:

```json
{
  "schema": "is2l-plugin-state/1",
  "hidden": ["example.hello-panel"],
  "disabled": [],
  "favourites": ["example.hello-vb"],
  "order": ["example.hello-panel:hello", "hexeditor", "example.hello-vb:hello"]
}
```

| Field | Meaning |
|---|---|
| `schema` | `is2l-plugin-state/1`. Written by the frame; not checked when the file is read |
| `hidden` | ids of the plug-ins the user hid |
| `disabled` | ids of the plug-ins the frame turned off because the program stopped while they loaded. Showing the plug-in again clears it |
| `favourites` | ids of the starred plug-ins, in the order they were starred. Left out when empty |
| `order` | the saved panel order: a list of panel keys. Left out when no panel was moved |

A panel key is the panel id of a built-in panel (`hexeditor`) or `<plug-in id>:<panel id>` for a plug-in's panel.
isleep2late Files also writes keys that start with `tab:`, `paneltab:`, `section:` and `fold:` into the same list;
that is why those four words cannot be plug-in ids. Keys the frame does not know are ignored.

The frame row cannot be hidden, whatever the file says. A `state.json` that cannot be read counts as empty (every
plug-in shown, the built-in order), with one line saying so in the Plug-ins window, until the next change is saved.
The file is written to a temporary file first and then moved into place.
