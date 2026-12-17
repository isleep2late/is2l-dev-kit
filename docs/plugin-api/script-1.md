# `script/1`

Script JSON (manifest kind `autopilot`, an inherited name) gains the `view.*` verbs (`ViewVerbs`) and `on:` events
`game.loaded | state.loaded | reset | frame` (frozen names: `game.loaded` means "the host opened a subject") plus
the document events `document.opened | document.changed` (read-only actions). The list is `ScriptEvents.Frozen`.
A manifest declares scripts under `contributes.scripts`.

## Script files (host runtime)

A script is a JSON file `{"format": "is2l-script", "version": 1, "id", "title", "permissions": [...], "vars": {...},
"main": [steps], "on": {"<event>": [steps]}}`. `main` runs once when the script starts; each `on` handler runs when
its event fires while the script is running. A bare list of steps is also accepted (the console uses it).

`contributes.scripts` entries are `{"id", "title", "path"}` or a path string. Data, part, panel and autopilot plug-ins
may contribute scripts. A script gets the permissions it lists that its plug-in was also granted, out of
`documents.read documents.write memory.read memory.write input.inject view.control debug`.

Steps (one key per step names it; `into` stores a result, `as` picks `hex u8 u16 u16be u32 u32be s32 ascii`):

| step | permission |
|---|---|
| `log`/`say` text, `set`/`add` name + `value`, `if` + `then`/`else`, `repeat` + `do` (+`as`), `while` + `do`, `wait` frames, `stop` | none |
| `prompt` (+`default`), `confirm`, `choose` + `options` | none |
| `doc.info`, `doc.list`, `doc.select`, `doc.read {offset,length}`, `doc.find hex or {text}` (+`from`), `doc.annotate {kind,offset,length,text}` | documents.read |
| `doc.write {offset,bytes}` (refused in document event handlers) | documents.write |
| `mem.read {address,length}` / `mem.write {address,bytes}` | memory.read / memory.write |
| `press "a+b"` (+`frames`), `release`, `stick {stick,x,y,frames}`, `touch {screen,x,y}` | input.inject |
| `debug.regs`, `debug.break {address,kind}`, `debug.step n`, `debug.watch {address,length,rw}` | debug |
| `view.*` with its arguments (`view.caps`, `view.fingerprint`, `view.log` need none) | view.control |

Values are numbers, `0x`/`$` hex, `$name` variables or `a op b` with one operator (`+ - * / % & | ^ << >> == != < > <= >=`).
Text interpolates `{name}` and `{name:x}`. Limits per run: 200000 steps, 100000 loop turns, 30 s, 1 MiB document
reads, 4096-byte memory reads. `frame` handlers skip frames while the previous one still runs.

The runtime (`src/Frame/Scripting` in this kit, `src/Services/Scripting` in isleep2late Files) uses only the SDK and the
BCL. In this kit the Script console runs it; `doc.*` steps act on documents opened through **Files**, and `mem.*`,
`press`/`stick`/`touch`, `debug.*` and `view.*` steps need a core that a core host plug-in has registered.
