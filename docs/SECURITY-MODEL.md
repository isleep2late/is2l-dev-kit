# Security model

## A plug-in is full-trust code

A panel plug-in is a .NET assembly that the Dev Kit loads into its own process. It runs with the same rights as the
Dev Kit, which are your user account's rights. It can:

- read, change and delete any file your account can;
- use the network;
- start other programs;
- read what the Hex Editor has open, through the plug-in API, and anything else in the process by other means;
- reach the other plug-ins loaded in the same process.

Each plug-in is loaded in its own assembly load context. That keeps the assemblies of different plug-ins apart. It
is **not** a sandbox and limits nothing.

Plug-in code runs:

- when the window starts (`Register`, and then whatever the panel does);
- when you run `is2l-dev-kit --plugins-report` or `--plugin-move`, which call `Register` to learn the panels.

A hidden plug-in is not loaded. Removing a plug-in deletes its files; a plug-in that is already loaded keeps running
until the Dev Kit closes.

Packages of the kinds `autopilot` and `data` carry files, not .NET code. A `core` package carries native code: it
needs the `native` permission and a signature by a trusted key, and the kit itself never starts a core. The Script
console runs the `script/1` scripts packages list under `contributes.scripts`; a script gets only the permissions its
package was allowed, and only from the list `documents.read`, `documents.write`, `memory.read`, `memory.write`,
`input.inject`, `view.control`, `debug`.

## The permissions dialog

A `/2` package that lists `permissions` is held until you answer the permissions dialog. It opens when the Dev Kit
starts and right after an install (on Android: when the Plug-ins page opens and after an install). **Allow** grants
the permissions; each one that can be withheld has its own box, so you can allow the package and switch single
permissions off. **Not now** keeps it running without any of them. The answers are kept in `plugins/consent.json` in
the data folder. `native` cannot be withheld: a package that brings native code is allowed whole or not at all.
A plug-in that asks to start a program gets a separate question each time (**Run it** / **Do not run**).

Permissions are consent, not a sandbox. They decide what the frame hands a plug-in through the API. A panel plug-in
is still .NET code running with your rights: it can read files and load native libraries of its own (P/Invoke,
`NativeLibrary`) whatever it was granted. The frame does check them on every call it serves: without `documents.write`
the documents it hands out are read-only and every save and patch export is refused, without `memory.read` a `/2`
plug-in's `ReadMemoryAsync` returns nothing, and a verb whose permission was not granted is refused before it is sent.
Those checks keep a well-behaved plug-in to what you allowed. They do not contain a hostile one: code in the same
process can open the files itself or reach the frame's objects by reflection, so a plug-in you would not trust with
everything should not be installed at all. Scripts are the exception: a `script/1` script is data the frame runs, and
it can do only what its permissions allow. The rule that native code needs a trusted signature covers the native
files the frame itself loads for a package. The `/2` install checks (required capabilities, native code only when
signed by a trusted key, `process.external` on the desktop only) run for `is2l-plugin/2` manifests only.

## What the install checks prove

Before it writes anything, the frame checks that a package

- is a zip with a valid `plugin.json`;
- lists every file with its SHA-256, holds nothing unlisted, and every hash matches;
- has no path that leaves the plug-in's own folder and no name the frame or Windows reserves;
- stays under the size caps as it is unpacked;
- asks for a plug-in API and a frame version this frame offers;
- when it carries `plugin.sig`: that the signature matches `plugin.json`.

These checks prove that the package is whole and, for a signed package, which key signed it. They do not prove that
the code is safe, and they say nothing about what the code will do.

The hashes are checked at install. The installed files are not hashed again at each start, so anything that can
write to your data folder can change an installed plug-in. Whatever can do that already has your account's rights.

## Signatures

A signature answers one question: was this package made by the holder of this key? See
[PACKAGE-FORMAT.md](PACKAGE-FORMAT.md) for the file format and the commands.

- An unsigned package installs and is labelled "Not signed: who made it is not checked."
- A package signed by a key you do not trust installs and is labelled as such.
- A package signed by a trusted key is labelled "Signed by `<name>` (key `<id>`)."
- A package whose signature does not match is always refused.
- After a plug-in is installed signed, a newer version must be signed by the same key, whether or not you trust that
  key. An unsigned or differently signed "update" is refused.
- Trusted keys are the one built into the frame (`isleep2late`, key id `bc266c0b45a65c83`) and the lines you add to
  `plugins/trusted-keys.txt`. Adding a line means: I let the holder of this key run code as me.
- Only the public half of the built-in key is in this repository (`src/Frame/Plugins/PluginSignature.cs`). The private
  key is not in the repository, its history or any build, and nothing in the kit can sign as `isleep2late`.
- There is no revocation list.

## The "Only signed plug-ins" switch

The Dev Kit has it: the box in the Plug-ins window, or `is2l-dev-kit --plugin-only-signed on`.

- On: a package installs only when it is signed by a trusted key. Unsigned packages and packages signed by an unknown
  key are refused.
- It is **off by default**.
- It is a rule for installing. Plug-ins that are already installed stay and still load.
- It is stored as the file `plugins/only-signed` in the data folder. A program running as you can delete that file,
  so the switch guards against a mistake, not against code that already runs on your account.

## The plug-in index

There is no default index, and the Dev Kit contacts nothing until you set one. If you set one, whoever controls that
address can offer packages to this machine. A download is checked against the size and SHA-256 the index states, must
be the plug-in the index named, and then passes the same install checks as any package. That protects the transfer;
it does not vouch for the publisher. Only `https://` addresses are accepted.

## The window that takes files

A running Dev Kit window listens on a local endpoint that only your own user account can reach (a named pipe on
Windows, a socket file in `/tmp` elsewhere), so that `is2l-dev-kit <file.is2lplug>` can hand a file to it. What
arrives there goes through the same checked install as **+ Add**.

## Advice

For users:

- Add only plug-ins from people you trust, as you would any program.
- Prefer signed packages from a key you have added yourself, and switch "Only signed plug-ins" on once the keys you
  need are in `trusted-keys.txt`.
- Do not set a plug-in index you do not control or trust.
- Hide or remove a plug-in that misbehaves, then restart.
- Do not run the Dev Kit with more rights than you need (not as an administrator, not as root).

For plug-in authors:

- Sign your packages, and keep the private key outside every repository, outside the folder you pack, and out of bug
  reports. `plugin-pack` refuses a key that lies inside the folder being packed.
- Publish your public key line (`./build.sh plugin-pack --trust-line`) somewhere your users can check it.
- A lost key cannot be replaced in place: users must remove the plug-in before a version signed by a new key
  installs. A leaked key lets anyone publish an "update" to your plug-in.
- Pack only what your plug-in needs.

To report a vulnerability in the Dev Kit itself, see [../SECURITY.md](../SECURITY.md).
