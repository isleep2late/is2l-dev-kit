# `view/1`

Verbs on the host's control server, routed to a per-core C export of the shape
`int <core>_view_set(uint32_t op, const void *buf, size_t len)` (the function type `is2l_view_set_fn`), or to the
`view_set` slot of `is2l-core/1`. Header `native/include/is2l_view.h`; ops `is2l_view_op`; results
`is2l_view_result`. SDK face `ICoreAccess.View` (`IViewHook`); verb names `ViewVerbs`.

| verb | args / reply |
|---|---|
| `view.caps` | -> `{version, matrixSlots, stereo, depthExport, screens[], fov, aspect, output, skipped}` |
| `view.fingerprint` | -> `{programId, buildId/sha1, region, shaderHashes[]}` |
| `view.gate` | `{programId, buildId, shaderHash?, stage?, slot?}` |
| `view.matrix` | `{mode: replace|premultiply|postmultiply, target: perspective|view|vp|slot:N, m[16], stage?}` |
| `view.fov_scale` | `{permille}` clamped 250..4000 |
| `view.aspect` | `{permille, axis: auto|x|y}` clamped 500..3000 |
| `view.output` | `{width, height, scale, layout}` |
| `view.stereo` | `{mode: off|sbs|anaglyph|depth, separation, convergence}` |
| `view.reset` | |
| `view.log` | `{on, maxDraws}` |

Safety: all state starts off; nothing is persisted natively; edits apply to a per-draw copy only, never to the
program's own memory or to snapshots; the view resets automatically when a program is loaded, on reset, when the core
stops, when a snapshot is restored and when the gate does not match; the host re-sends the plug-in's last config after
`StateLoaded`; the gate is checked in the native hook on every draw and a mismatch is skipped silently and counted in
`caps.skipped`; matrices must be finite.

The Dev Kit itself runs no core, so these verbs reply `unsupported` until a core host plug-in registers one.
