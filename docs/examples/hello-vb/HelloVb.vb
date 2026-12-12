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
