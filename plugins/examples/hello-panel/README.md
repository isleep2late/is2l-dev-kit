# Hello panel (example plug-in)

One class that implements `IIs2lPlugin`, one panel, one button. The button asks the host what it has open
(`context.Game`: that is the API's name for whatever the host has open) and reads its first four bytes with
`context.ReadMemoryAsync`. In IS2L Dev Kit "what the host has open" is the file open in the Hex Editor.

Build and pack it from the repository root:

```bash
./build.sh example
```

That is the same as:

```bash
dotnet build plugins/examples/hello-panel/HelloPanel.csproj -c Release
mkdir -p artifacts/plugins/hello-panel
cp plugins/examples/hello-panel/bin/Release/net10.0/HelloPanel.dll artifacts/plugins/hello-panel/
cp plugins/examples/hello-panel/plugin.json artifacts/plugins/hello-panel/
./build.sh plugin-pack artifacts/plugins/hello-panel artifacts/plugins/example.hello-panel-1.0.0.is2lplug
```

Do not build with `-o` into the pack folder: that also writes the SDK project's own output there (the SDK dll, a
deps.json and a runtimeconfig.json), and the package would carry them. The frame always gives a plug-in its own SDK.

Then **+ Add panel** in the main window (or `is2l-dev-kit --add-plugin <file>`) and restart: a "Hello plug-in" tab
appears.
