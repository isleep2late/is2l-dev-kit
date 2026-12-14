# `re/1`

Feature name: **IS2L Dev Kit Decompiler (powered by Ghidra's SLEIGH/decompiler)** (owner D9, `ReBranding`); never
"Ghidra" alone. NOTICE and LICENSE ship in the about screen and THIRD-PARTY.

- Native `is2l_sleigh`: libsla + decompiler as an in-process library, own glue (nothing from LGPL r2ghidra), built
  from the decompiler C++ sources of the Ghidra 12.1.2 release zip; no `GPL/DemanglerGnu`, no jar.
- Bundled on every platform including iOS (owner D1); disassembly-only (`has_decompiler = 0`) if the library is over
  10 MB per build.
- Header `native/include/is2l_sleigh.h`, `IS2L_SLEIGH_API_VERSION 1`: `is2l_sleigh_api_version`, `is2l_sleigh_caps`,
  `is2l_sleigh_open_language(sla, pspec, cspec)`, `is2l_sleigh_close_language`, `is2l_sleigh_cancel_new/set/free`,
  `is2l_sleigh_disasm`, `is2l_sleigh_pcode`, `is2l_sleigh_decompile`, `is2l_sleigh_free`. Every work call takes an
  `is2l_re_limits` and an `is2l_re_cancel`, returns `IS2L_RE_CANCELLED` or `IS2L_RE_LIMIT` instead of hanging or
  killing the app. Bytes and symbols come through `is2l_re_host` callbacks (an `IDocument` or a core's live memory).
- SDK `IRe`: `Caps` (`ReCaps {Version, HasDisasm, HasPcode, HasDecompiler, MaxInstructions, LanguagesLoaded}`),
  `OpenLanguageAsync(slaPath, pspecPath, cspecPath)` with paths from `DataFiles("sleigh-language")`, and
  `DisasmAsync`, `LiftPcodeAsync`, `DecompileAsync`, each with a mandatory `ReLimits` and a `CancellationToken`,
  returning `ReResult<T>` with `ReStatus`.
- A disassembly-only build reports `HasDecompiler=false`; plug-ins built against the full surface keep working.
- Desktop: an "Install Ghidra" button (owner D3), user-initiated download with size shown and confirmation; the real
  Ghidra is reached through `IExternalTool` + `process/1`.
- The Game Boy SM83 language comes after 1.0.6, once its license is checked (owner D10).
