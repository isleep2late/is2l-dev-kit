# `core/1` and `core/1.native`

Header: `native/include/is2l_core.h`, `IS2L_CORE_API_VERSION 1`.

A core is a native library that runs some program inside the host and exposes its memory, screens and controls to
plug-ins. The Dev Kit ships no core and runs none itself; this page is for people who write one.

- `core` manifests carry `contributes.systems[]` and `contributes.cores[]` (`bridge: is2l-core/1`), a per-RID `files`
  map with SHA-256, the `native` permission and a trusted signature. The `bridge` field has one other frozen value,
  inherited from the application the frame was cut from; the Dev Kit does not use it.
- Android: a native core is a dlopen-able `.so`, hash-verified, copied into app-private storage; never an executable,
  never loaded from shared storage.
- iOS: no native plug-ins.
- `core/1.native` is a build-time switch (true on desktop and sideloaded Android, false on iOS).
- No host code per core: input mapping, persistent storage and the entry in the host's list come from the manifest's
  system JSON (`SystemSpec`). Some `SystemSpec` field names are inherited from the application the frame was cut from
  and are frozen in API 2.
- `bridge: is2l-core/1`: the library exports `is2l_core_get_api(version)` and returns `is2l_core_api`, a vtable that
  starts with `struct_size` and `api_version` and ends in `IS2L_CORE_RESERVED_SLOTS` reserved pointers. Slots:
  `caps_json, init, load, unload, deinit, reset, run_frame, set_input, set_touch, screen_count, screen, audio,
  battery_size, battery_read, battery_write, state_size, state_save, state_load, memory_read, memory_write, view_set,
  debug, verb`. A null slot means unsupported. The host passes `is2l_host` (log, debug_event callback, 16 reserved).
  Status codes `is2l_status`. Screens `is2l_screen` with optional `second_eye` and `depth`.
- New fields only ever take reserved slots; the host checks `struct_size` before reading a slot.
- In the Dev Kit, `IPluginContext2.Core(system)` returns `null` until a core host plug-in registers that system with
  `KitCores.Register`.
