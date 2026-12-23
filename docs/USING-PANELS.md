# Using panels and plug-ins

This is the user's side of the frame on the desktop: the main window, the Plug-ins window, the Arrange panels window
and the command line.

## The main window

- **Tabs.** One tab per shown panel: the built-in tools first (Hex Editor, Files, Dev Kit Decompiler, Memory, Script
  console), then the panels of added plug-ins (marked with a puzzle-piece) in the order the plug-ins load, unless
  you starred or moved something. Each built-in can be hidden in the Plug-ins window like any other panel.
- **Find a panel.** Typing in the box at the top leaves only the tabs whose title, panel id or plug-in id contains
  the text. Enter selects the first one left. Clearing the box brings every tab back.
- **+ Add panel (.is2lplug)** opens a file chooser and installs the chosen packages.
- **Arrange panels** opens the window that moves panels.
- **Plug-ins** opens the plug-in list.
- The line at the bottom says what the last action did.

## The built-in tools

- **Hex Editor**: any file as bytes (see the README).
- **Files**: packages and programs; open, browse members, edit a member in the Hex Editor and take it back, repack.
- **Dev Kit Decompiler**: load a program, disassemble, decompile, follow references, write bytes, save a patch. Needs
  the library from `./build.sh sleigh`.
- **Memory**: search, watch and freeze values in the file open in the Hex Editor or in a core plug-in's memory.
- **Script console**: a button that opens the console window; pick a script and press Run, or type `help`.

## Add

**+ Add panel (.is2lplug)** in the main window and **+ Add plug-in (.is2lplug)** in the Plug-ins window do the same:
a file chooser (it lists `*.is2lplug`, and can be switched to zip files or all files; several files can be picked),
then the checked install described in [PACKAGE-FORMAT.md](PACKAGE-FORMAT.md). The answer is either
"`<name> <version>` is installed. Restart the app to use it." or "The plug-in was not installed: `<reason>`. Nothing
was changed."

A panel plug-in's tab appears at the next start.

`is2l-dev-kit <file.is2lplug>` installs the file and opens the window with the Plug-ins list showing the result. When
a Dev Kit window is already running on the same data folder, the file goes to that window instead and no second
window starts.

## Hide and show

Every row in the Plug-ins window except the frame's own has a **Shown** box.

- Unticking it hides the plug-in: its tabs leave the main window at once. The code of an added plug-in that was
  loaded keeps running until the Dev Kit is closed; the status line says so.
- A hidden panel plug-in is not loaded at the next start, so its code does not run.
- Ticking it shows the plug-in again. A built-in comes back at once. An added panel plug-in that was hidden when the
  Dev Kit started comes back at the next start, because it was not loaded.
- **Show all** shows every plug-in again. It leaves the stars and the order alone.
- The frame row ("Plug-ins (the frame)") cannot be hidden.

When every panel is hidden the main window says so and points to the Plug-ins window.

## Favourite

The star on a row makes the plug-in a favourite. Favourites come first: their panels lead the tab row, in the order
you starred the plug-ins, and they are the first group in the Plug-ins window. Press the star again and the plug-in
is back in its usual place. With no star nothing is reordered.

## Update

Each added plug-in's row has **Update from file**: pick a package of the same plug-in with a higher version. The
answer names the installed and the offered version. A file that is another plug-in, or not newer, is refused and
nothing changes. A plug-in that was installed signed takes only an update signed by the same key, also when you do not trust that key.

When a plug-in index is set (the address box in the Plug-ins window, then **Use**), **Check plug-in updates** lists
what the index offers, with **Install** or **Update** on each offer, and each row also gets **Update from index**.
There is no default index.

An updated panel plug-in is used from the next start. Its saved place in the panel order is kept.

The built-in Hex Editor updates with the Dev Kit itself, or through an added plug-in that replaces it.

## Remove

**Remove** takes an added plug-in out, with every installed version of it. It acts on the first press and asks no
question, so keep the package file if you may want the plug-in again. Its tab leaves at the next start. Its own data
folder is kept. Its star and its panels' saved places are forgotten.

A built-in can be hidden, not removed; its row says so. For a plug-in that replaces a built-in the button reads
**Back to built-in**.

## Filter the plug-in list

The **Filter plug-ins** box in the Plug-ins window leaves the rows whose name, id or summary contains the text.

The list is grouped: favourites first, then "Frame", "Built-in tools", "Added panels", "Scripts" and "Content". Under
the rows it shows what could not be loaded and the loader's lines (what each plug-in logged while it registered).
**Open plug-in folder** shows the path of the folder the plug-ins are installed in.

## Arrange

**Arrange panels** lists the tabs of the main window. Drag a row by its handle, or pick a row and use **Move up**,
**Move down**, **Move to top**, **Move to bottom** (Alt+Up, Alt+Down, Alt+Home, Alt+End).

- The order is saved at once and is there after a restart.
- Favourites stay first. A favourite cannot be moved below the favourites, and another panel cannot be moved in among
  them; the window says so. Among the favourites, moving a panel past a panel of another starred plug-in moves the
  whole plug-in (the star order changes); moving it past a panel of its own plug-in moves only that panel.
- A hidden panel keeps its place: steps jump over it, and it is where it was when it is shown again.
- A panel of a plug-in added later goes to the end, unless its plug-in says where it wants to sit (see below).
- A plug-in that replaces a built-in tool takes that tool's place: its panel stands where the tool stood, under the
  tool's own key, so the order you saved, the tool's star and the tool's hidden state carry over to it. Hiding the
  tool's row hides the replacement. If you installed your own replacement of a tool and the app also brings one, yours
  keeps running.
- A new panel whose plug-in names a row in `extensions."view.place".after` sits right after that row, also under an
  order you saved before it came. A row that does not exist puts it at the end.
- Removing a plug-in forgets its panels' places; updating it keeps them.

## Reset the order

**Reset order** (in the Arrange panels window and in the Plug-ins window) asks first, then puts every panel back in
the built-in order. With stars, the question says how many favourites will still lead and offers two choices:
**Reset order** keeps the stars, **Reset order and un-star all** takes them away too. Hidden panels stay hidden
either way.

## Permissions

A package that asks for permissions (for example `documents.read`) is held until you answer the permissions dialog,
which opens when the Dev Kit starts and right after an install. **Allow** grants them, each permission that can be
withheld has its own box, and **Not now** keeps the package without any. A plug-in that asks to start another
program is asked about each time. Permissions decide what the frame hands a plug-in; they do not hold back a plug-in
that sets out to do harm, because its code runs inside the Dev Kit with your rights. The details are in
[SECURITY-MODEL.md](SECURITY-MODEL.md).

## Only signed plug-ins

The box **Only signed plug-ins** in the Plug-ins window makes the frame refuse every package that is not signed by a
key it trusts. It is off by default. Plug-ins already installed stay. See [SECURITY-MODEL.md](SECURITY-MODEL.md).

## The command line

Every option does one thing, prints one answer and exits. None of them opens a window.

| Command | What it does | Exit code |
|---|---|---|
| `is2l-dev-kit` | opens the window | 0 |
| `is2l-dev-kit <file.is2lplug>` | installs the file, then opens the window with the result; or hands the file to the window that is already running and exits | 0 |
| `is2l-dev-kit --add-plugin <file.is2lplug>` | installs a package | 0 installed, 1 refused |
| `is2l-dev-kit --plugin-update <plug-in id> <file.is2lplug>` | updates an installed plug-in from a newer package of the same id | 0 updated, 1 refused |
| `is2l-dev-kit --remove-plugin <plug-in id>` | removes an added plug-in | 0 removed, 1 not (not installed, or a built-in) |
| `is2l-dev-kit --plugin-hide <plug-in id>` | hides a plug-in | 0 hidden, 1 not (the frame row) |
| `is2l-dev-kit --plugin-show <plug-in id>` | shows it again | 0 |
| `is2l-dev-kit --plugin-show-all` | shows every plug-in | 0 |
| `is2l-dev-kit --plugin-star <plug-in id>` | makes it a favourite | 0 when it is a favourite afterwards, else 1 |
| `is2l-dev-kit --plugin-unstar <plug-in id>` | takes the star away | 0 when it is not a favourite afterwards, else 1 |
| `is2l-dev-kit --plugin-move <panel id> up\|down\|top\|bottom` | moves one panel along the tab row and prints the sentence the Arrange window would show | 0 moved, 1 nothing changed |
| `is2l-dev-kit --plugin-reset-order` | puts the built-in order back and keeps the stars | 0 |
| `is2l-dev-kit --plugin-reset-order unstar` | puts the built-in order back and takes the stars away | 0 |
| `is2l-dev-kit --plugin-only-signed on\|off` | switches "Only signed plug-ins" | 0 when the setting is as asked afterwards, else 1 |
| `is2l-dev-kit --plugins-report` | prints the state of everything (below) | 0 |
| `is2l-dev-kit --version` | prints `IS2L Dev Kit: frame 1.0.6, plug-in API 2` | 0 |
| `is2l-dev-kit --help` | prints the usage | 0 |
| any other option, a wrong number of arguments, or any other argument (a file that is not a `.is2lplug`, two files) | prints the usage, opens no window | 2 |

A **plug-in id** is the `id` of its `plugin.json` (`example.hello-panel`), or `hexeditor` for the Hex Editor. A
**panel id** is the key on the `place` lines of the report: `hexeditor`, or `<plug-in id>:<panel id>` for a plug-in's
panel (`example.hello-panel:hello`).

`--plugins-report` and `--plugin-move` load the installed panel plug-ins to learn their panels, so they run each
plug-in's `Register`.

### The report

```
IS2L Dev Kit: frame 1.0.6, plug-in API 1, head desktop, store /home/you/.is2l-dev-kit/plugins
plugin frame.plugins | Panel | 1.0.6 | built-in | shown
plugin hexeditor | Panel | 1.0.6 | built-in | shown
plugin example.hello-panel | Panel | 1.0.0 | installed | shown | Not signed: who made it is not checked.
plugin example.hello-vb | Panel | 1.0.2 | installed | shown | favourite 1 | Signed by Docs test (key 080b1918a7a4b83d, trusted by you).
plugin example.steps | Script | 1.0.0 | installed | shown | Not signed: who made it is not checked.
plugin example.words | Data | 1.0.0 | installed | shown | Not signed: who made it is not checked.
panel example.hello-panel hello "Hello plug-in"
panel example.hello-vb hello "Hello from VB"
order saved 3: example.hello-panel:hello,hexeditor,example.hello-vb:hello
place 1 | example.hello-vb:hello | shown | favourite | Hello from VB
place 2 | example.hello-panel:hello | shown | Hello plug-in
place 3 | hexeditor | shown | Hex Editor
loader Hello panel (example): registered on desktop, frame 1.0.6, API 1
loader Hello panel (example) 1.0.0: loaded
loader Hello panel in Visual Basic (example): registered from Visual Basic
loader Hello panel in Visual Basic (example) 1.0.2: loaded
```

| Line | Meaning |
|---|---|
| first line | product, frame version, API version, head, and the folder the plug-ins are stored in |
| `plugin` | one per plug-in: id, kind, version, source (`built-in`, `installed`, `replaced by a plug-in`), `shown` or `hidden`, the favourite's rank, and for an installed plug-in what its signature says |
| `problem` | something that could not be read (a broken installed folder, a bad line in `trusted-keys.txt`, an unreadable `state.json`) |
| `panel` | one per panel a loaded plug-in added: plug-in id, panel id, title |
| `order` | the saved panel order, or "none saved" |
| `place` | the tab row as it will be shown: place, panel key, `shown` or `hidden`, `favourite`, title |
| `script` | one per script a plug-in registered |
| `loader` | what each plug-in logged, and whether it loaded |

The example above is a report from a test run of the first snapshot of this repository, 2026-12-12 (only the folder
on its first line is changed). It had the two example panels, a script package and a content package installed; "Docs test" was a
throwaway key made for that run. That frame had two built-in rows and plug-in API 1. A 0.0.5-beta kit (frame 1.0.6) says
`plug-in API 2` on the first line, lists six built-in rows (`frame.plugins`, `hexeditor`, `files`, `re`, `memory`,
`scripts`), and gives the five built-in tools the first five places when nothing was moved.
