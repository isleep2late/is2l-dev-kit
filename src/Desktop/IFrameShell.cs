using System.Collections.Generic;
using Avalonia.Controls;
using Isleep2late.Files.Services.Plugins;

namespace Isleep2late.Files.Desktop;

public interface IFrameShell
{
	Window Window { get; }

	IReadOnlyList<string> PluginLoadLog { get; }

	IReadOnlyList<LoadedPanel> AddedPanels { get; }

	IReadOnlyList<PanelOrderView> PanelOrderViews();
}
