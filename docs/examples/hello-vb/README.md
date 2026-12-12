# Hello panel in Visual Basic (example plug-in)

The smallest panel plug-in, written in Visual Basic: one class that implements `IIs2lPlugin` and adds one tab with one
line of text. It shows that a plug-in does not have to be C#.

Build and pack it from the repository root:

```bash
dotnet build docs/examples/hello-vb/HelloVb.vbproj -c Release
mkdir -p artifacts/plugins/hello-vb
cp docs/examples/hello-vb/bin/Release/net10.0/HelloVb.dll docs/examples/hello-vb/plugin.json artifacts/plugins/hello-vb/
./build.sh plugin-pack artifacts/plugins/hello-vb artifacts/plugins/
```

That writes `artifacts/plugins/example.hello-vb-1.0.0.is2lplug`. Add it with **+ Add panel** or

```bash
artifacts/desktop/linux-x64/is2l-dev-kit --add-plugin artifacts/plugins/example.hello-vb-1.0.0.is2lplug
```

and start the Dev Kit: a "Hello from VB" tab appears.

The guide is [../../WRITING-A-PLUGIN.md](../../WRITING-A-PLUGIN.md).
