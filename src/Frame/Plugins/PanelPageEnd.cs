using System;

namespace Isleep2late.Files.Services.Plugins;

public sealed class PanelPageEnd(Action close)
{
	private bool there;
	private bool ended;

	public void End()
	{
		ended = true;
		if (there || PluginHost2.ProofPlant == "panel-page-left-open")
			close();
	}

	public void Opened()
	{
		there = true;
		if (ended && PluginHost2.ProofPlant != "panel-page-left-open")
			close();
	}
}
