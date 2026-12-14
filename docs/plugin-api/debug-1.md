# `debug/1`

Verbs (`DebugVerbs.Verbs`) on the app control server, routed to the core export (ops `IS2L_DEBUG_BREAK/STEP/REGS/WATCH`
in `is2l_view.h`, or the `debug` slot of `is2l-core/1`): `debug.break {addr, kind}`, `debug.step {count}`,
`debug.regs`, `debug.watch {addr, len, rw}`. Events (`DebugVerbs.Events`): `debug.hit {kind: break|watch, addr, pc,
regs}`, `debug.stopped`, `debug.resumed`, delivered through `ICoreAccess.Debug` (`IDebugHook`) and to scripts. Names
and shapes are frozen in 1.0.6; per-core implementations reply `unsupported` until a plug-in or `ext.*` adds them.
