# Security

## A plug-in is code you choose to run

A panel plug-in is a .NET assembly loaded into the IS2L Dev Kit process. It runs with the same rights as the frame:
it can read and write the files your user account can, use the network, and start other programs. The frame loads
each plug-in in its own `AssemblyLoadContext`; that keeps versions apart and is **not** a sandbox.

What the frame checks before it writes anything from a `.is2lplug` package:

- the package is a zip with a valid `plugin.json` (schema `is2l-plugin/1` or `is2l-plugin/2`);
- every file is listed in `plugin.json` with its SHA-256, nothing unlisted is inside, and every hash matches;
- no path leaves the plug-in's own folder, and no name is reserved by the frame or by Windows;
- the plug-in API and frame version it asks for are ones this frame offers;
- a `plugin.sig`, when present, is a valid ECDSA P-256 signature over the exact bytes of `plugin.json`;
- for an `is2l-plugin/2` package: the capabilities it requires are offered, native code comes only with a signature
  by a trusted key, and `process.external` is asked for on the desktop only.

A package that asks for permissions is held until you answer the permissions dialog; a plug-in that wants to start
another program is asked about on every launch. Permissions are consent, not a sandbox: a panel plug-in is .NET code
with your account's rights and can load native libraries of its own whatever it was granted.

These checks prove that the package is intact and, for a signed package, which key signed it. They do not prove that
the code is safe. Add plug-ins only from people you trust.

## Signatures and trusted keys

- An unsigned plug-in installs and is labelled "Not signed: who made it is not checked."
- A plug-in signed by a key the frame does not trust installs and is labelled as such.
- A plug-in signed by a trusted key is labelled "Signed by <name> (key <id>)."
- Trusted keys are the lines of `plugins/trusted-keys.txt` in the data folder (`<name> <base64 public key>`), plus the
  one public key built into the frame (`PluginSignature.BuiltInKeys`: `isleep2late`, key id `bc266c0b45a65c83`, the
  same key isleep2late Files trusts).
- **Only signed plug-ins** (Plug-ins window, or `--plugin-only-signed on`) refuses everything that is not signed by a
  trusted key. It is off by default.
- Once a plug-in is installed signed by a trusted key, a newer version must be signed by the same key.
- There is no revocation list. If a signing key leaks, remove its line and ship a frame without it.

This repository holds public keys only. The private key behind the built-in key is not in this repository, not in
its history and not in anything it builds; isleep2late keeps it elsewhere. Private keys never belong in this
repository, in a package, or in a bug report.

## The plug-in index

The frame has no default index. If you set one (an `https://` address only), whoever controls that address can offer
packages to this machine. Downloads are checked against the SHA-256 and size the index states and must be the plug-in
the index named; that protects the transfer, not the publisher's intent.

## Reporting a problem

Please report a vulnerability privately to the repository owner (GitHub: "Report a vulnerability" on the Security tab,
when the repository has it enabled) instead of opening a public issue. Say which version you ran (`is2l-dev-kit
--version`), the operating system, and the smallest package or steps that show the problem. Do not attach private
keys or personal files.

## Reporting a security problem

Report it privately with **Report a vulnerability** on the Security tab of the `isleep2late/is2l-dev-kit` repository on
GitHub, not in a public issue. Say which version you used, what you did and what happened.
