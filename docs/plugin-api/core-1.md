# `core/1` and `core/1.native`

Header: `isleep2late-Files/native/include/is2l_core.h`, `IS2L_CORE_API_VERSION 1`.

- `core` manifests carry `contributes.systems[]` and `contributes.cores[]` (`bridge: libretro | is2l-core/1`), a
  per-RID `files` map with SHA-256, the `native` permission and a trusted signature.
- Android: a native core is a dlopen-able `.so`, hash-verified, copied into app-private storage; never an executable,
  never loaded from shared storage.
- iOS: no native plug-ins; data/script/view plug-ins drive statically linked cores.
- `core/1.native` is a build-time switch (true on desktop and sideload Android, false on iOS). There is no Google
  Play build (owner D8).
- No app code per core: input mapping, save slots and states, battery, cheats and the Systems page entry come from the
  manifest/system JSON (`SystemSpec`).
- `bridge: libretro` runs in the existing lrhost child; reports `video/1` mono only.
- `bridge: is2l-core/1`: the library exports `is2l_core_get_api(version)` and returns `is2l_core_api`, a vtable that
  starts with `struct_size` and `api_version` and ends in `IS2L_CORE_RESERVED_SLOTS` reserved pointers. Slots:
  `caps_json, init, load, unload, deinit, reset, run_frame, set_input, set_touch, screen_count, screen, audio,
  battery_size, battery_read, battery_write, state_size, state_save, state_load, memory_read, memory_write, view_set,
  debug, verb`. A null slot means unsupported. Hosted in the child process. The host passes `is2l_host` (log,
  debug_event callback, 16 reserved). Status codes `is2l_status`. Screens `is2l_screen` with optional `second_eye`
  and `depth`.
- New fields only ever take reserved slots; the host checks `struct_size` before reading a slot.
