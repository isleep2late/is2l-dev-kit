using Isleep2late.Files.Services;
using Isleep2late.Files.Views;

namespace Isleep2late.Files;

public sealed class AppShell : Shell
{
	public const string HomeRoute = "home";

	public AppShell()
	{
		FlyoutBehavior = FlyoutBehavior.Disabled;
		BackgroundColor = Ui.Bg;
		SetBackgroundColor(this, Ui.Surface);
		SetForegroundColor(this, Ui.Text);
		SetTitleColor(this, Ui.Text);
		SetNavBarHasShadow(this, false);
		Items.Add(new ShellContent { Title = HostInfo.ProductName, Route = HomeRoute, ContentTemplate = new DataTemplate(typeof(HomePage)) });
	}
}
