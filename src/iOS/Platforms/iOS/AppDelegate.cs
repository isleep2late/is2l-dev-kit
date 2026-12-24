using Foundation;
using Isleep2late.Files.Platforms.iOS;
using Isleep2late.Files.Views;
using UIKit;

namespace Isleep2late.Files;

[Register("AppDelegate")]
public class AppDelegate : MauiUIApplicationDelegate
{
	private static readonly CoreFoundation.OSLog AppLog = new("com.isleep2late.devkit", "app");

	protected override MauiApp CreateMauiApp()
	{
		Ui.Failed = static (what, ex) => AppLog.Log(CoreFoundation.OSLogLevel.Error, $"{what}: {ex}");
		TaskScheduler.UnobservedTaskException += static (_, e) =>
		{
			AppLog.Log(CoreFoundation.OSLogLevel.Error, $"Unobserved task exception: {e.Exception}");
			e.SetObserved();
		};
#if KIT_COMPILED_IN_EXAMPLE
		try
		{
			CompiledInExample.Register();
		}
		catch (Exception ex)
		{
			AppLog.Log(CoreFoundation.OSLogLevel.Error, $"The example that is built into this app was not registered: {ex}");
		}
#endif
		return MauiProgram.CreateMauiApp();
	}

	public override bool OpenUrl(UIApplication application, NSUrl url, NSDictionary options) =>
		IncomingPlugins.Handle(url) || base.OpenUrl(application, url, options);
}
