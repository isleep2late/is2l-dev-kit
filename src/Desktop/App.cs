using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Isleep2late.Files.Services;

namespace Isleep2late.Files.Desktop;

public sealed class App : Application
{
	public override void Initialize()
	{
		Name = HostInfo.ProductName;
		RequestedThemeVariant = ThemeVariant.Dark;
		Styles.Add(new FluentTheme());
	}

	public override void OnFrameworkInitializationCompleted()
	{
		if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
			desktop.MainWindow = new ShellWindow();
		base.OnFrameworkInitializationCompleted();
	}
}
