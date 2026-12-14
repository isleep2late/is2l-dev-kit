# `files/1`

- `IFileTypeRegistry`: built-ins plus every enabled plug-in's `contributes.formats/openers/containers`. Replaces
  DesktopDropRouter's private table; today's routes are the built-in seed, byte-identical.
- Resolution order: magic (longest wins, then priority) -> container sniff (zip, ar, tar, gzip, 7z, CPIO, decrypted
  3DS containers) -> OS MIME -> extension -> raw bytes -> Hex Editor. `FormatMatch.Reason` says which step won.
- Sources are `IByteSource` with a `VirtualPath`: a filesystem path, a SAF/security-scoped URI, or a container path
  such as `app.apk!/lib/arm64-v8a/libfoo.so` or `pkg.deb!/data.tar.xz!/usr/bin/foo`. Members open without
  extraction. Caps: depth 4 (`VirtualPath.MaxDepth`), 50,000 entries (`MaxEntries`), per-platform size cap.
- APK/IPA/deb refinement is `format` data, not frame code. Entry points: Android intent, iOS document open, Linux
  xdg/.desktop + PluginOpenRelay, DesktopDropRouter, in-app picker. Chooser with "always use" per format.
- PatchLibrary's executable refusal stays inside patch import only; the registry opens such files read-only.
