# Writing a panel plug-in

A panel plug-in is a .NET assembly with one public class that implements `IIs2lPlugin`. The frame loads the assembly
at start, calls `Register`, and shows every panel the class adds as a tab. This guide walks through
`plugins/examples/hello-panel`, then lists the whole context API, then the languages.

Everything here describes the desktop head. The 0.0.5-beta desktop head was run on a virtual X
display with the hello-panel and hello-scripts examples. The Android head has only been built; what it changes for a plug-in is
in [BUILDING.md](BUILDING.md).

## 1. The project file

`plugins/examples/hello-panel/HelloPanel.csproj`:

```xml
<Project Sdk="Microsoft.NET.Sdk">

	<PropertyGroup>
		<TargetFramework>net10.0</TargetFramework>
		<AssemblyName>HelloPanel</AssemblyName>
		<RootNamespace>Is2lExamples.HelloPanel</RootNamespace>
		<Version>1.0.0</Version>
		<LangVersion>14</LangVersion>
		<Nullable>enable</Nullable>
		<ImplicitUsings>disable</ImplicitUsings>
		<EnableDynamicLoading>true</EnableDynamicLoading>
		<GenerateDependencyFile>false</GenerateDependencyFile>
	</PropertyGroup>

	<ItemGroup>
		<ProjectReference Include="..\..\..\build\Isleep2late.Plugins.Sdk\Isleep2late.Plugins.Sdk.csproj" Private="false" ExcludeAssets="runtime" />
		<PackageReference Include="Avalonia" Version="12.1.6" ExcludeAssets="runtime" />
	</ItemGroup>

</Project>
```

What matters in it:

- **`net10.0`.** The frame runs on .NET 10, and a plug-in targets the same runtime.
- **The SDK reference.** `Isleep2late.Plugins.Sdk` (in `build/Isleep2late.Plugins.Sdk`) holds the interfaces:
  `PluginApi.cs` has the API 1 types this guide uses, and `Capabilities.cs`, `PluginContext2.cs`, `Documents.cs`,
  `Re.cs` and `Video.cs` have the frozen `/2` surface described in [plugin-api](plugin-api/README.md). Reference it as a compile-only reference: `Private="false"` and
  `ExcludeAssets="runtime"`. The frame always gives a plug-in its own copy of the SDK, whatever the package carries.
- **Avalonia 12.1.6, compile-only.** The desktop frame's window is Avalonia 12.1.6, and a desktop panel is an Avalonia
  control. `ExcludeAssets="runtime"` keeps Avalonia's files out of your output; the frame's loaded copy is used.
- **`EnableDynamicLoading`** marks the project as a plug-in.

If your project lives somewhere else, change the path of the `ProjectReference`. A project inside this repository can
import `build/Isleep2late.Plugins.Sdk.props` instead, which adds the SDK reference; that form copies the SDK next to
your assembly, so do not pack it.

## 2. The entry type

`plugins/examples/hello-panel/HelloPanel.cs` in short:

```csharp
using Avalonia.Controls;
using Isleep2late.Plugins;

namespace Is2lExamples.HelloPanel;

public sealed class HelloPlugin : IIs2lPlugin
{
	public void Register(IPluginContext context)
	{
		context.AddPanel(new PanelSpec("hello", "Hello plug-in", () => Build(context)));
		context.Log($"registered on {context.Head}, frame {context.FrameVersion}, API {context.ApiVersion}");
	}

	private static Control Build(IPluginContext context)
	{
		var stack = new StackPanel { Spacing = 8, Margin = new Avalonia.Thickness(16) };
		stack.Children.Add(new TextBlock { Text = "Hello from a plug-in", FontSize = 18 });
		return stack;
	}
}
```

Rules the loader applies:

- The class is **public**, not abstract, has a public constructor without parameters, and is in the assembly that
  `plugin.json` names in `assembly`. The loader creates every such class in that assembly and calls `Register` on
  each. An assembly without one is reported ("has no public class that implements IIs2lPlugin") and skipped.
- `Register` is called **once per start**. It is called when the window starts, and also by the command-line options
  `--plugins-report` and `--plugin-move`, which run without a window. So `Register` only registers: do not create
  controls in it, and do not assume a window exists. Build the controls in the function you hand to `PanelSpec`.
- An exception thrown from `Register` skips the plug-in: none of its panels are added, and the Plug-ins window names
  it with the exception. The frame keeps running.
- If the process dies or hangs while a plug-in loads, the next start turns that plug-in off and says so in the
  Plug-ins window; ticking **Shown** there tries it again.

## 3. `AddPanel` and `PanelSpec`

```csharp
context.AddPanel(new PanelSpec(id, title, create));
```

| Part | Meaning in the Dev Kit |
|---|---|
| `id` | the panel's id inside your plug-in. The frame's key for the panel is `<plug-in id>:<id>` (for the example: `example.hello-panel:hello`); the saved panel order and `--plugin-move` use that key. Use a different `id` for every panel you add |
| `title` | the tab's text |
| `create` | a function that returns the panel's content. On the desktop it must return an Avalonia `Control`. The desktop frame calls it once, on the UI thread, when it builds the tab, and puts the result in a scroll viewer. If it throws, or returns something that is not a control, the tab shows a line that says so. (The Android head expects a .NET MAUI `View` and calls the function each time the panel is opened) |
| `Group` (optional, default `"Plug-ins"`) | not used by the Dev Kit |
| `System` (optional, default `null`) | not used by the Dev Kit |

`AddPanel` works only while `Register` runs. Called later it throws `InvalidOperationException`.

A plug-in may add several panels; each is a tab. Hiding or starring works per plug-in; moving works per panel.

## 4. The context API, member by member

`IPluginContext` is the only thing the frame hands to a plug-in. This is every member and what the bare frame
answers:

| Member | Type | What the Dev Kit returns or does |
|---|---|---|
| `PluginId` | `string` | the `id` from your `plugin.json` |
| `Head` | `string` | `"desktop"` in the desktop frame (`PluginApi.HeadDesktop`); an Android head answers `"android"` (`PluginApi.HeadAndroid`) |
| `FrameVersion` | `string` | `"1.0.6"` |
| `ApiVersion` | `int` | `2` (`PluginApi.Version`, which is `PluginApi.Frozen`) |
| `PluginFolder` | `string` | the folder your package was unpacked to: `<data folder>/plugins/installed/<id>/<version>`. Read the files you packed from here. Do not write here |
| `DataFolder` | `string` | a folder for your own data: `<data folder>/plugins/data/<id>`. It exists before `Register` is called. It is kept when the plug-in is updated and when it is removed |
| `Game` | `PluginGame?` | what the host has open. In the Dev Kit that is the file open in the Hex Editor: `System` is `"file"`, `Title` is the file's full path (its display name when it has no path), `Sha1` is the empty string (the Dev Kit does not compute it). `null` when no file is open, and always `null` under `--plugins-report` and `--plugin-move`. It is read fresh each time you ask |
| `AddPanel(PanelSpec)` | `void` | adds a tab; see above |
| `AddAutoMode(AutoModeSpec)` | `void` | registers a script (an id, a title and the script text). The Dev Kit accepts it and lists it as a `script` line in `--plugins-report`; the Script console does not run it (it runs `contributes.scripts` entries instead, see `plugins/examples/hello-scripts`). Like `AddPanel`, it works only inside `Register` |
| `ReadMemoryAsync(ulong address, int length)` | `Task<byte[]?>` | reads from what the host has open. In the Dev Kit: `length` bytes of the file open in the Hex Editor starting at byte offset `address`, as the editor holds it (unsaved edits included). Fewer bytes come back when the file ends first. `null` when an `is2l-plugin/2` package was not granted `memory.read`, when no file is open, when `length` is 0 or less or more than 16 MiB, when `address` is at or past the end, or when the read fails. It may be called from any thread |
| `Log(string)` | `void` | adds the line, with your plug-in's name in front, to the loader log: the lines at the bottom of the Plug-ins window and the `loader` lines of `--plugins-report` |
| `Settings` | `IReadOnlyDictionary<string, string>` | a read-only copy of the settings the plug-in saved through `IPluginContext2.SettingsStore` (kept in `settings.json` in its data folder); empty until it saves one |

The example's button uses `Game` and `ReadMemoryAsync` together: it shows the path of the file open in the Hex Editor
and its first four bytes.

The object the frame passes also implements `IPluginContext2` (`sdk/2`): `context.V2()` returns it, and
`context.Has("doc/1")` asks for a capability. Its members (permissions, settings store, storage, documents, the
decompiler, cores, external programs) are in [plugin-api/sdk-2.md](plugin-api/sdk-2.md); what this bare frame answers
for each one is in [plugin-api/README.md](plugin-api/README.md#what-this-frame-implements). In short: documents work
with the `documents.read` permission (editing, saving and patch export need `documents.write`), `Re` and
`SendVerbAsync` are not wired in the kit, and `Has` reports every
frozen capability, so also be ready for `NotSupportedException` and `null`.

The other types of the SDK:

| Type | What it is |
|---|---|
| `IIs2lPlugin` | the interface your class implements: `void Register(IPluginContext context)` |
| `PluginApi` | constants: `Version` and `Frozen` (2), `FrozenFrame` (`"1.0.6"`), `HeadDesktop` (`"desktop"`), `HeadAndroid` (`"android"`), `HeadIos` (`"ios"`; this kit's iOS head runs in the iPhone simulator, is not run on a device and is not published), `SchemaV1`, `SchemaV2`, `ExtVerbPrefix`, `Unsupported`, `NeedsNewerHost` |
| `PanelSpec` | a panel: `Id`, `Title`, `Create`, optional `Group` and `System` |
| `AutoModeSpec` | a script: `Id`, `Title`, `Script` |
| `PluginGame` | a record with `System`, `Title`, `Sha1`; see `Game` above |

## 5. What a plug-in may bring along

- **Other managed assemblies.** Put them beside your main assembly in the package. When your code asks for an
  assembly, the frame answers in this order: an assembly the frame itself has already loaded with that name (the SDK,
  Avalonia, the .NET libraries); then what a `<your assembly>.deps.json` beside your assembly points to, if you
  packed one; then `<name>.dll` in your assembly's folder. So you cannot bring your own copy of something the frame
  already carries, and you do not need to.
- **Your own files.** Anything else in the package is unpacked beside the assembly and is found through
  `context.PluginFolder`.
- Each plug-in is loaded in its own load context, which is never unloaded. That is why adding, updating and removing
  a panel plug-in take effect at the next start.

Errors after loading: an exception on the UI thread (a button handler, for example) is caught by the main window,
which drops that step and shows the exception in its status line. An exception on a thread of your own is not
caught and can end the process.

## 6. The manifest

`plugins/examples/hello-panel/plugin.json`:

```json
{
  "schema": "is2l-plugin/1",
  "id": "example.hello-panel",
  "name": "Hello panel (example)",
  "version": "1.0.0",
  "kind": "panel",
  "api": 1,
  "frame": "1.0.6",
  "heads": ["desktop"],
  "assembly": "HelloPanel.dll",
  "author": "isleep2late",
  "summary": "An example panel plug-in: a tab that reads the first bytes of what the host has open."
}
```

You do not write the `files` list; the pack tool does. Every field is described in
[PACKAGE-FORMAT.md](PACKAGE-FORMAT.md).

### Where the panel sits

A panel that `replaces` a built-in tool takes that tool's place (its tab, its place in the order, its star and its
hidden state). A new panel can say where it wants to sit, after a row given by its id:

```json
"extensions": { "view.place": { "after": "files" } }
```

Hosts that offer `view/1.1` read this key; older hosts ignore it and put the panel at the end, so do not list
`view/1.1` in `requires` only for this. A plug-in can check `context.Has("view/1.1")` to know whether its place was
honoured.

### A panel the app draws for you

`PanelSpec.Create` may return an `Is2l.Host.IPanelProvider` instead of a toolkit view. The panel then describes
itself as a list of `PanelNode` records and each head draws them with its own controls, so one assembly serves the
desktop and the phone. The manifest asks for the `panel/1` capability next to `host/1`.

- `Open("panel", parts)` returns an `IPanelScreen`; return null for a surface name you do not draw.
- `View()` returns the whole tree. Every node has an id that is unique in the tree and stays the same between calls;
  the host changes only what differs, so focus and half-typed text survive a redraw.
- The host copies every list of the tree (`Children`, `Choices`, `Rows`, `Cells`, `Columns`) when `View()` returns. You may
  keep one list and change it in place between two calls: the change is seen at the next `View()`, so call
  `parts.Changed()` after it. Do not change a list on another thread while `View()` may run; give a new list instead.
- A tree may be 32 levels deep. One that is deeper, uses an id twice or holds itself (a list that is among its own
  `Children`) is refused like an exception from `View()`: one line with the reason, and the app keeps running.
  So is one with the id `surface.fault` in its first level, which is the id of that line.
  So is one with a width, a height, a least width or a weight that is not a number or has no end.
- `ActAsync` receives each press, toggle, choice and committed text. While one runs, further acts are dropped unless
  their node sets `Overlaps`. Call `parts.Changed()` when something changes outside an act.
- `parts.Ask` opens the head's own dialogs and pickers. `parts.Port<T>()` returns an object the app offers, or null.
- An `Entry` keeps what the user types; raise its `Revision` to put a new `Value` into it.
- An exception from `Open` or `View` puts one reason line in the panel's place; the app keeps running.
- What is typed into an entry is committed when Enter is pressed, when the focus leaves and before any other act. See
  "Typing and pressing" below for what arrives while an act runs.
- `Enabled = false` on a group, card, row, wrap, fold or panes disables everything inside it.

#### Typing and pressing

One click, one tap and one key are each one action of the user. An action that commits text and presses a control, such
as a click on a button straight after typing, gives the `Commit` first and the press after it.

What arrives while an act of yours is still running:

- The `Commit` waits until the act ends and is then given, unless the entry got another `Value` or `Revision` or went
  away meanwhile. While the act is an `Edit` or a `Commit` of the same entry, another `Value` is taken as your answer to
  that text (a search that keeps what it is told, trimmed or in lower case) and what was typed after it is still given;
  only a raised `Revision` replaces it. Text committed again before it was given replaces the text that waits, unless a
  press waits for that text.
- The press (or toggle or choice) that belongs to the same action as the `Commit` waits for it, however long the commit
  takes. If an `Edit` from `LiveAfter` is still running, the order is `Edit`, `Commit`, press. The press waits for that
  `Edit` also when the `Commit` did not have to, because the entry has `Overlaps`. The press is not made when the commit
  fails or is not given, or when its control is gone or disabled by then.
- Text that was typed back to the committed one after an `Edit` told you something else, such as a word that is deleted
  again, is told with one more `Edit` when the entry is left or a control is pressed. There is no `Commit` then. The
  press of the same action waits for that `Edit`.
- Everything else is dropped and never made later: a second press, a press of a later action, and any press while an act
  of the user runs (a press, a toggle, a choice, the commit of an earlier action, the `Open` of a picker), also when it
  follows typing. The typed text is not lost in these cases, only the press is.
- A control with `Overlaps` is not dropped. It waits for a commit of its own action that is already running, and for
  nothing else.

A press without `Overlaps` is made in its turn or not at all. So one that waits is dropped as soon as another act of
the user is given to you, which only a control with `Overlaps` can do: type, Start, then Stop gives the text and Stop,
and never Start after Stop. A further press that is itself dropped does not take the waiting one away.

A waiting press with `Overlaps` stays, because a lost Stop is worse than a late one: type, Stop, then Mute (both with
`Overlaps`) gives the text, Mute and Stop. It is dropped only when its commit fails, when its control goes or is
disabled, or when the same control is used again; then the last use counts. So a Stop can reach you after a later press
of another control with `Overlaps`. Give `Overlaps` only to controls that may be told in another order.

A control with `Overlaps` is given at once, so Stop can also reach you before the text that still waits. Text typed
after a waiting press, and a picker opened after it, come after it, also when their node has `Overlaps`.

All cases, for one press (a press, a toggle or a choice). "Its commit" is a commit given by the same action. "Other act"
is every running act that is neither an `Edit` nor its commit.

| Its commit | Running | The press | With `Overlaps` |
|---|---|---|---|
| none | nothing | is made | is made |
| none | an `Edit` or another act | is dropped | is made |
| none, but an `Edit` given by the same action | an `Edit` | waits for the `Edit` | is made |
| has ended | nothing | is made | is made |
| has ended | an `Edit` | waits for the `Edit` | is made |
| has ended | another act | is dropped | is made |
| runs | nothing else, or an `Edit` | waits for both | waits for its commit |
| runs | another act | is dropped | waits for its commit |
| waits | an `Edit` | waits: `Edit`, `Commit`, press | is made |
| waits | another act | is dropped | is made |
| failed | anything | is dropped | is dropped |
| any | any, and an earlier press waits | is dropped | is made; the waiting press is dropped unless it is of another control with `Overlaps` |

| While a press waits | The press |
|---|---|
| what it waits for has ended | is made, once |
| its commit fails, is replaced or cannot be given | is dropped |
| its control is gone or disabled, or the row or choice it names is gone | is dropped |
| another act of the user is given | is dropped; with `Overlaps` only when that act is of the same control |
| another press is dropped, or an `Edit` fails | keeps waiting |
| text committed earlier still waits | keeps waiting, the text comes first |
| more text is typed, or a picker is opened | keeps waiting and comes first |

The panel is not drawn anew while a mouse button is down on it, or while a finger is down on one of its buttons, for two
seconds at most. So a line that comes or goes when the text is committed does not move the button away from under the
pointer. The press is still judged by the tree you describe at that moment: it is not made when its control is gone or
disabled there. A pointer held for more than two seconds can lose its press when the button moves.

With the keyboard, Tab to a button and Space on it are two actions, and so are Enter in an entry and a click on a
button. The first one commits. If that commit is still running at the second one, the press is dropped; if the commit
has ended, the press arrives. The same holds for a press made while an `Edit` runs when no text is left to commit, for
example after Escape. So keep a `Commit` short: store the text, do the slow work outside the act and call
`parts.Changed()` when it is done.

#### What `panel/1.1` adds

A host that offers `panel/1.1` draws the kinds and properties below. A panel that cannot do without them lists
`panel/1.1` in the manifest's `requires`. A plug-in that has something to show either way asks for `panel/1` and adds
the newer panel only when `context.Has("panel/1.1")` is true; keep the code that uses the new members in methods and
classes of its own, as the example does, because an older host does not have those members.

| Node | Properties | What it does |
|---|---|---|
| `Entry` | `Input` (`Text`, `Number`, `Hex`, `Url`), `Min`, `Max`, `Step` | letters that cannot belong to the input are not accepted; a number is brought into its limits when it is committed; `Step` adds up and down buttons |
| `Entry` | `Input = Number` | takes fractions when `Min`, `Max` and `Step` are all unset or when one of them has a fraction; a comma counts as the point and the add-on is given a point. When those that are set are whole, only whole numbers are taken: a number typed or pasted with a point or a comma (`2.75`, also `2.0`) is not committed and the last committed text comes back. For fractions between whole limits set a `Step` such as 0.01. A minus sign can always be typed, so a number means the same typed and pasted: below `Min` it becomes `Min`, and the entry shows it |
| `Entry` | `MaxLength` | the longest text. In a `Number`, `Hex` or `Url` entry, blanks and a leading `0x` are taken off before the length counts, so a pasted `0x02024284` fits in 8 digits; the add-on gets the digits without `0x`. In a `Hex` entry that holds for a paste behind, before or into other digits too, with or without `MaxLength`. A paste that is still too long loses the end of what was pasted; the text behind it stays. On Android only the text before and after a paste is known: when something was taken away and nothing stands in front of the change, the whole text counts as replaced and the caret goes to its end, otherwise it goes to the end of the part that changed. Where a paste over old digits looks the same as one beside digits that stayed, the caret and what is cut off can therefore differ from the desktop. A longer value from the add-on is cut at its end when it is committed |
| `Entry` | | blanks and line ends in a pasted number, and in an entry of one line those in pasted hex digits and around a pasted address, are gone at once, as a pasted `0x` is |
| `Entry` | `Lines` | more than 1 gives an entry of that many lines: Enter starts a new line, Ctrl+Enter or leaving the entry commits |
| `Entry` | `LiveAfter` | an `Edit` act that many milliseconds after the last letter (50 at least), besides the `Commit` |
| `Entry` | | Escape puts the last committed text back. On the desktop, Ctrl+Z after a paste brings back the text from before the paste, also when blanks, `0x` or a too long end were taken off |
| `Picker` | `Value` | names the choice by its text. It wins over `Index`, survives a change of `Choices` and is shown even when `Choices` does not hold it |
| `Picker` | `Search` | a search line over the choices |
| `Picker` | `FillOnOpen` | an `Open` act when the picker opens; put the choices into the next `View()`. `Hint` is shown until they come |
| `List` | `Rows`, `Lines`, `Follow`, `Hint` | rows by id (`new PanelLine("id", "text")`), at most `Lines` high, staying at the end when `Follow` is set and the user has not scrolled back; `Hint` when it is empty |
| `Table` | `Columns`, `Rows` | a `PanelColumn` has a header, a `Weight` and `AtEnd` for numbers; a `PanelCell` has a text, an `Ink` and `Bold` |
| `List`, `Table` | `Selectable`, `Value` | rows can be chosen: a `Choose` act with the row's id in `Text`; `Value` is the id of the chosen row |
| `Panes` | children with `Weight` and `MinWidth` | the children stand side by side and scroll on their own; on a narrow screen they stand one above the other |
| `Heading` | `Landmark` | marks a heading that an app may list in its jump list and find in its search. It is never drawn like the app's own section headers |
| any | `Mono`, `MinWidth`, `Size = PanelTextSize.Large` | monospaced text, a least width (inside a `Wrap` too), one size above `Title` |
| `Text` | `Selectable` | the text can be selected on Android too |

An open picker is not touched while the user chooses: changed choices are shown when it closes, and the row that was
chosen is given with its place in the new list. The mouse wheel over a closed picker scrolls the panel.
A row or a choice is always given with its place in the tree you described last, also when the press waited while a
filter made the list shorter. If it is not in the list any more, nothing is given.
`parts.ScrollTo("id")` scrolls to a node after the next draw; if a closed fold hides the node, it scrolls to the fold.
Nothing moves when the node is already whole in view; otherwise its start goes to the top. To keep buttons in sight
beside a result line, put both in one `Group` and scroll to the group.
The `Text` of a `List`, `Table` or `Panes` is only for a host that does not know the kind: it is printed in its place.

#### What `panel/1.2` adds

A host that offers `panel/1.2` answers the questions below. Ask for it the same way as for `panel/1.1`: list it in
`requires` when the panel cannot do without it, or check `context.Has("panel/1.2")` (in a screen,
`parts.Has("panel/1.2")`) and keep the code that uses the new members in methods and classes of its own.

`parts.Ask` has more answers:

| Member | What it does |
|---|---|
| `Choose(title, text, options)` | a question with one button for each option. The answer is the place of the chosen option, or `HostPanels.Closed` (-1) when the question was closed without choosing. Closing is an answer of its own: it is never taken for the last option |
| `Tell(title, text)` | a message that waits until it is closed |
| `Copy(text)` | puts the text on the clipboard; true when it did |
| `SaveFile(title, name, write)` | asks where to save and calls `write` with the stream to fill. The answer is where the file went, or null when nothing was saved. The desktop shows its save dialog; the phone keeps the file in the app's exports folder and offers to share it |
| `OpenLink(address)` | opens a web address in the system's browser. Only `http` and `https` addresses are opened; false for anything else, and when no browser took it |
| `OpenFolder(path)` | shows a folder in the system's file manager when the folder is there; false on the phone |

`PickFiles` on the phone holds to `patterns` and to `many`: a picked file whose name fits none of the patterns is left
out and named in the status line, and one file is given when one was asked for.

A picked file says more about itself:

| Member | What it does |
|---|---|
| `LocalPath` | the path of the file itself when it has one, else null. It is never the path of a copy |
| `OpenSeekableAsync(token)` | a stream that can seek. When the file's own stream cannot, its bytes are read into memory first |
| `CanWrite` | whether `WriteAsync` can work for this file |
| `WriteAsync(write, token)` | calls `write` with a stream to fill and then puts what was written in the place of the file, all or nothing: when `write` throws or is cancelled, the file is as it was. A link stays a link. False when the file cannot be written; the app says why in its status line |

On the desktop a picked file has a path and can be written back, and `SaveFile` writes all or nothing in the same way. On
the phone, in this app, a picked file can be read and sought but not written: `LocalPath` is null and `CanWrite` is
false. An app built on the kit can give files that do more. A file from an app written before `panel/1.2` answers no
path, no writing and a copy that can seek.

An app whose ask was written before `panel/1.2` still answers: `Choose` is closed, `Tell` goes to the status line, and
the others say that nothing was done. So read the answer instead of taking it for granted.

A panel can show another of its surfaces in a window of its own; on the phone that is a page of its own:

- `parts.Open("name", "Title", argument)` asks your provider for the surface `name` and shows that screen in its own
  window or page. The task ends when it is closed: with the text the opened screen gave to `parts.Close(result)`, or
  with null when the user closed it, when your provider has no such surface or when the app cannot open one.
- In the opened screen `parts.Argument` is the text given to `Open`, and `parts.Close(result)` closes it. In a screen
  that was not opened this way `Argument` is null and `Close` does nothing.
- Before the user closes an opened window or leaves an opened page, the host asks the screen's `MayClose`. Answer false
  to stay open, for example after asking with `parts.Ask.Choose` whether unsaved text may go. A screen that throws
  there is closed. `parts.Close` is not asked, and neither is the end of the app; on iOS the back swipe is not asked.
- What a screen opened is closed when that screen closes.
- `Shown(true)` is called when a screen comes on screen, and `Shown(false)` when it leaves: when its tab or page is
  no longer in front, on a phone also when another page covers it (a question of its own asked with `Choose` may be
  one) or the app is no longer in front, and before it is closed. Each change is told once, and `Shown(false)` always
  comes before `Dispose`.
  Stop a timer there and start it again in `Shown(true)`. The first `Shown(true)` comes after the screen was first
  drawn, so call `parts.Changed()` when it changes what the screen shows.

`MayClose` and `Shown` are members of `IPanelScreen` that have a body of their own, so a screen that does not need
them leaves them out.

New kinds and properties:

| Node | Properties | What it does |
|---|---|---|
| `Picture` | `Value`, `Width`, `Height`, `Text` | shows the picture the app has for the key in `Value`. With `Width` and `Height` it has that size; with one of them the other follows the shape of the picture; with none it has the picture's own size, one unit for each dot. It is never wider than its room. `Text` says what the picture shows: it stands in the place until the picture is there, and it is what an older host prints |
| `Secret` | `Value`, `Hint`, `Text` | a box for a password or a key that the app keeps under the name in `Value` (the node's id when `Value` is not set). What is typed is shown as dots and is kept when Enter is pressed, when the focus leaves and before any other act, like the text of an entry; the box is empty again afterwards and says that the secret is set. A Clear button takes it away. `Hint` is shown while nothing is set; `Text` names the box for a screen reader and is what an older host prints |
| `Card` | `Tone` (`Plain`, `Accent`, `Good`, `Warn`, `Danger`) | a tinted card with an edge in that colour, for a note, a result or a warning |
| `Button`, `Row` | `Chosen` | draws the button, or the whole row, as the one that is chosen, for example one of several buttons that work as a choice. It changes nothing but the look: set it from your own state |
| `Group` | `Framed` | a thin frame round the rows of the group. It has no fill, so cards inside it stay visible |
| `Button` | `Size` `Tiny` with a `Weight` in a `Row` | on a phone the button has a narrow edge, so that several fit side by side; it stays high enough for a finger |
| `Button` | `Subtitle` | a second, smaller line under the text of the button |
| `Progress` | `Part` not set | progress without a known end: a bar that keeps moving until `Part` is set |
| `Hold` | `Text`, `Subtitle`, `Role`, `Overlaps` | a button that tells when it is pressed and when it is let go: a `Down` act and an `Up` act with its id, each with the time in `At` |
| `Native` | `Value`, `Text`, `Width`, `Height` | a place where the app puts a control of its own, named in `Value`. Where the app has no control of that name, the words in `Text` are shown instead |

A picture is named and not sent: the tree carries a key, and the app supplies the picture for it, at once or later. The
place is painted when the picture arrives, so give it a size and the page does not jump. In this app, and in an app
that does nothing else about it, the key is the path of a picture file in your package, with `/` between folders, such
as `pictures/mark.png`; a file under that path in the add-on's `DataFolder` is found too. A key outside those two
folders is refused, and so is a file of more than 8 MB. PNG and JPEG files are shown on every head. A picture that is
not there yet is looked for again each time the page is redrawn, so write the file and call `parts.Changed()`. One key
is one picture: when the picture changes, give it another key. An app built on the kit gives its own answer to a key through
`PanelHead.Pictures`.

A secret never reaches the add-on. When it is kept or cleared, the screen gets a `Commit` act with the node's id,
`On` saying whether it is set now, and no `Text`; `parts.HasSecret("name")` says the same at any time. The text is in
no tree, no act and no log line, and a screen reader is given the name of the box and not what is typed in it. The
app decides what a name stands for, where the text is kept and what may use it,
through `PanelHead.Secrets`. This app keeps no text at all: it remembers until it closes that the name was set, so a
panel can be tried out here. An app without a place for secrets shows the box disabled and says so.

Every act says when the user did it: `act.At` is the value of `Stopwatch.GetTimestamp()` at that moment, so
`Stopwatch.GetElapsedTime(act.At)` is how long ago it was. An act that had to wait for another one keeps the time of
the press, not the time at which it was given. `At` is 0 on a host that does not offer `panel/1.2`.

A hold button is for what lasts as long as the finger does. Its `Down` is a press like any other: it is told in its
turn, and while another act of yours runs it is not told at all unless the node has `Overlaps`. Once a `Down` was told,
its `Up` always follows, exactly once: when the user lets go, and also when the press is taken away from the button,
when the button goes away, is disabled or is folded away, when the screen is hidden, and when it closes, before
`Shown(false)` and `Dispose`. An `Up` waits for an act that is running, so end what the `Down` started in the `Up` and
do not wait for it inside the `Down`. The page is redrawn while the button is held.

A `Native` node is for what the described kinds cannot draw: the app owns the control and everything it does, and the
panel only says where it stands. `parts.HasNative("name")` says whether the app has a control of that name, so a panel
can leave the place out. The control is made when the node first appears, one for each place, kept while the node
stays, and given back to the app when the node goes; another name in `Value` is another control. Nothing the user does
in it reaches the panel as an act: a control that has something to tell does so through a port of the app. This app
has one, `kit.slider`, so that the kind can be tried; an app built on the kit names its own through
`PanelHead.Natives`.

`plugins/examples/described-panel` is a complete example; its second panel holds every kind and refreshes itself four
times a second, and its third panel shows what `panel/1.2` adds, with two pictures in the `pictures` folder of the
package. An app built on the kit draws the same nodes in its own rows through a slot named `HostPanels.SlotOf(row)`,
which has a built-in answer when no add-on fills it.

## 7. Build and pack

For the example, from the repository root:

```bash
./build.sh example
```

For your own plug-in, the same three steps by hand:

```bash
dotnet build path/to/MyPanel.csproj -c Release
mkdir -p stage
cp path/to/bin/Release/net10.0/MyPanel.dll path/to/plugin.json stage/
./build.sh plugin-pack stage
```

`plugin-pack` reads `stage/plugin.json`, lists every other file in the folder with its SHA-256 under `files`, and
writes `<id>-<version>.is2lplug` into the folder you called it from. Give a second argument to choose the output
file or folder. It skips files and folders whose name starts with a dot, and it stops with the file's name when a
name is one the frame would refuse.

Pack only what the plug-in needs: your assembly, the assemblies it brings, your own files. Do not build with `-o`
straight into the pack folder: that also writes the SDK's own output there. Leave out the `.pdb`, the
`.runtimeconfig.json`, the SDK and Avalonia.

## 8. Install, update, remove

| Step | In the window | On the command line |
|---|---|---|
| Install | **+ Add panel (.is2lplug)** in the main window, or **+ Add plug-in (.is2lplug)** in the Plug-ins window | `is2l-dev-kit --add-plugin <file.is2lplug>` |
| Update | **Update from file** on the plug-in's row, with a package of the same id and a higher version | `is2l-dev-kit --plugin-update <id> <file.is2lplug>` |
| Remove | **Remove** on the plug-in's row | `is2l-dev-kit --remove-plugin <id>` |
| See what loaded | the lines at the bottom of the Plug-ins window | `is2l-dev-kit --plugins-report` |

A new, updated or removed panel plug-in takes effect at the next start of the Dev Kit. While you develop, raise
`version` in `plugin.json` for each package you want to install over the last one: the same version is refused as
already installed, and a lower one is refused because it would never be used. Or remove the plug-in and add it again.

`--plugins-report` is the quickest check that a package loads (these are its lines for the example; the five built-in
tools take places 1 to 5):

```
plugin example.hello-panel | Panel | 1.0.0 | installed | shown | Not signed: who made it is not checked.
panel example.hello-panel hello "Hello plug-in"
place 6 | example.hello-panel:hello | shown | Hello plug-in
loader Hello panel (example): registered on desktop, frame 1.0.6, API 2
loader Hello panel (example) 1.0.0: loaded
```

More about each action is in [USING-PANELS.md](USING-PANELS.md). Signing a package is in
[PACKAGE-FORMAT.md](PACKAGE-FORMAT.md).

## 9. Languages

The frame loads a managed .NET assembly and looks for a class that implements `IIs2lPlugin`. Any language that
compiles to such an assembly for .NET 10 can be used.

| Language | Status |
|---|---|
| C# | used by `plugins/examples/hello-panel`; built, packed, installed and shown as a tab |
| Visual Basic | used by `docs/examples/hello-vb`; built, packed, installed and shown as a tab |
| F# | not tried. Nothing in the loader is specific to a language, so it is expected to work. An F# plug-in must pack `FSharp.Core.dll` beside its assembly, because the frame does not carry it |
| other languages with a .NET compiler | not tried |

The whole Visual Basic plug-in (`docs/examples/hello-vb/HelloVb.vb`):

```vb
Imports Avalonia
Imports Avalonia.Controls
Imports Avalonia.Media
Imports Isleep2late.Plugins

Public NotInheritable Class HelloVbPlugin
	Implements IIs2lPlugin

	Public Sub Register(context As IPluginContext) Implements IIs2lPlugin.Register
		Dim line As String = "Hello from a Visual Basic plug-in: " & context.PluginId & " on frame " & context.FrameVersion & ", plug-in API " & context.ApiVersion.ToString() & "."
		context.AddPanel(New PanelSpec("hello", "Hello from VB",
			Function() As Object
				Return New TextBlock With {.Text = line, .Margin = New Thickness(16), .TextWrapping = TextWrapping.Wrap}
			End Function))
		context.Log("registered from Visual Basic")
	End Sub
End Class
```

Its project file is the C# one with the C#-only properties removed; see
[examples/hello-vb/README.md](examples/hello-vb/README.md) for the build and pack commands.

What is not possible:

- **A plug-in without a managed entry class.** A library written only in C, C++, Rust or another language that
  compiles to machine code cannot be a plug-in by itself: the loader needs a .NET class. A managed plug-in can call
  into a native library it brings (P/Invoke); that has not been tried in the Dev Kit, and the frame finds such a
  library only through a `.deps.json` packed beside your assembly, or through the system's usual library search.
- **Script languages.** The Dev Kit hosts no general interpreter (no Python, Lua or JavaScript panels). Its only
  script language is `script/1` JSON ([plugin-api/script-1.md](plugin-api/script-1.md)), run by the Script console.
- **Panels without Avalonia on the desktop.** The tab's content must be an Avalonia `Control`. A plug-in that only
  wants to run code at start can add no panel at all; it still loads and `Register` still runs.
- **Unloading.** A loaded plug-in stays in the process until the Dev Kit closes.
