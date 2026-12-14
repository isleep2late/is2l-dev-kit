# `view/1`

Verbs on the ONE app control server (src/Services/Control), routed to a per-core C export of shape
`int <core>_view_set(uint32_t op, const void *buf, size_t len)`: `mds_view_set`, `azahar_view_set`, `eden_view_set`,
and the `view_set` slot of `is2l-core/1`. Header `native/include/is2l_view.h`; ops `is2l_view_op`; results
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

Safety: all state starts off; nothing persisted natively; edits apply to a per-draw copy only, never game memory or
save states; automatic reset on ROM load, reset, core stop, state load and gate mismatch; the host re-sends the
plug-in's last config after `StateLoaded`; the gate is checked in the native hook every draw and a mismatch skips
silently and counts in `caps.skipped`; matrices must be finite. 3DS aspect `auto` resolves to [1][1] only after a log
confirms it. If the 3DS/Switch camera cuts fire, two-eye 3D plus patch-based wider views counts as their 3D (owner
D12).
