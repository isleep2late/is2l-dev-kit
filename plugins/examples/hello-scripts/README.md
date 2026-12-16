# hello-scripts

A data plug-in with no code: it contributes two `script/1` scripts under `contributes.scripts`.

- `scripts/header-peek.json` reads the first bytes of the open document and names ELF and zip containers.
- `scripts/find-text.json` asks for a text and lists where it occurs, up to 50 hits.

Pack it with `./build.sh example` (it is packed next to hello-panel), add the `.is2lplug` in Plug-ins, allow the
`documents.read` permission when the dialog asks, open a file in **Files**, then open **Script console** and run a script. The scripts read the document opened
through Files, not the file open in the Hex Editor.
