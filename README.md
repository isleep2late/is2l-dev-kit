# IS2L Dev Kit

> **Work in progress.** This is an early snapshot ahead of the 0.0.1 beta. Parts are unfinished and untested, and anything here may change.

IS2L Dev Kit is a bare application frame that hosts plug-ins. It is the frame of the application
*isleep2late Files* with everything except the frame taken out: a window, a row of panels, the panel and plug-in
management, and one built-in tool, a Hex Editor. Every other feature is a plug-in: a `.is2lplug` file that a user adds,
hides, stars, moves, updates and removes.

It is for developers who want to write panels and plug-ins, and for anyone who wants a small host to run them in.
A `.is2lplug` built against this repository loads in isleep2late Files 1.0.6, and the reverse, because both use the
same plug-in SDK (API 1), the same package format and the same signature format
(see [docs/COMPATIBILITY.md](docs/COMPATIBILITY.md)).

## What is in the frame

- A main window with one tab per panel, a panel search box, **+ Add panel (.is2lplug)**, **Arrange panels** and
  **Plug-ins**.
- The Plug-ins window: add, hide and show, star (favourites come first), update from a file or from an index you set,
  remove, filter, "Only signed plug-ins".
- The Arrange panels window: move single panels, reset the order.
- A checked install: a package is refused, with the reason and with nothing written, unless every file in it matches
  the SHA-256 its `plugin.json` states.
- Signatures (ECDSA P-256) and a list of keys you trust.
- The Hex Editor: any file as bytes, with edit, search, replace and a value decoder.
- The same actions from the command line.
- The plug-in SDK (`build/Isleep2late.Plugins.Sdk`), the package tool (`./build.sh plugin-pack`), a C# example
  (`plugins/examples/hello-panel`) and a Visual Basic example (`docs/examples/hello-vb`).

## What it is not

- It carries no plug-ins besides the two examples, and no content.
- It is not a sandbox. A plug-in is code that runs with the frame's own rights. Read
  [docs/SECURITY-MODEL.md](docs/SECURITY-MODEL.md) before you add a plug-in you did not write.
- It has no plug-in store and no default plug-in index. Nothing is contacted until you set an index address yourself.
- It does not update itself.
- It does not run scripts. Script packages and scripts a plug-in registers are stored and listed, and nothing in the
  Dev Kit runs them.

## Quick start (Linux)

You need the .NET SDK 10.0.302 or a later 10.0 feature band (`global.json`), `bash` and `python3`.

```bash
./build.sh desktop
./build.sh example
artifacts/desktop/linux-x64/is2l-dev-kit --add-plugin artifacts/plugins/example.hello-panel-1.0.0.is2lplug
artifacts/desktop/linux-x64/is2l-dev-kit
```

The window opens with a **Hex Editor** tab and a **Hello plug-in** tab. `./build.sh proof` builds and runs the
frame's own checks. Other systems, and what has and has not been run, are in [docs/BUILDING.md](docs/BUILDING.md).

## What has been run

| System | Status |
|---|---|
| Linux x64 desktop | built and run (window on a virtual X display, and the command line) |
| Windows desktop | not built, not run |
| macOS desktop | not built, not run |
| Android | compiled into an APK (`./build.sh android`); never installed or started |

## Write a plug-in

A panel plug-in is one class:

```csharp
using Avalonia.Controls;
using Isleep2late.Plugins;

public sealed class Hello : IIs2lPlugin
{
	public void Register(IPluginContext context)
	{
		context.AddPanel(new PanelSpec("hello", "Hello", () => new TextBlock { Text = "Hello from a plug-in" }));
	}
}
```

plus a `plugin.json` that names it, packed into a `.is2lplug` with `./build.sh plugin-pack`. The step-by-step guide,
every member of the context API and what the bare frame answers for each, and the languages you can use are in
[docs/WRITING-A-PLUGIN.md](docs/WRITING-A-PLUGIN.md).

## Documents

| Document | What it covers |
|---|---|
| [docs/BUILDING.md](docs/BUILDING.md) | building and running on Linux, Windows, macOS and Android; what is untested |
| [docs/WRITING-A-PLUGIN.md](docs/WRITING-A-PLUGIN.md) | a panel plug-in step by step, the context API, languages, pack, install, update, remove |
| [docs/PACKAGE-FORMAT.md](docs/PACKAGE-FORMAT.md) | the `.is2lplug` format exactly: `plugin.json`, kinds, versions, caps, paths, `plugin.sig`, the index, the store, `state.json` |
| [docs/USING-PANELS.md](docs/USING-PANELS.md) | for users: add, hide, favourite, update, remove, search, arrange, reset; the command line |
| [docs/SECURITY-MODEL.md](docs/SECURITY-MODEL.md) | what a plug-in can do, what the checks prove, signing, "Only signed plug-ins", advice |
| [docs/COMPATIBILITY.md](docs/COMPATIBILITY.md) | what is shared with isleep2late Files 1.0.6 and what differs |
| [SECURITY.md](SECURITY.md) | how to report a vulnerability |
| [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) | the packages a desktop build carries |

## Names you will meet

| Thing | Value |
|---|---|
| Product | IS2L Dev Kit |
| Executable | `is2l-dev-kit` |
| Data folder (desktop) | `~/.is2l-dev-kit` (the user profile folder on Windows) |
| Frame version | 1.0.6 |
| Plug-in API | 1 |
| Package extension | `.is2lplug` |
| Built-in plug-in ids | `frame.plugins` (the frame, always shown), `hexeditor` (the Hex Editor) |

Some names in the plug-in API come from the application the frame was cut from and are kept so that one package
loads in both: `IPluginContext.Game` means "what the host has open" (in the Dev Kit: the file open in the Hex Editor),
`AddAutoMode` and `AutoModeSpec` mean "a script", and the manifest kind for a script package is the word `autopilot`.

## Licence

MIT, see [LICENSE](LICENSE). Third-party packages: [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
