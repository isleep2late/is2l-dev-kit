using Android.App;
using Android.Runtime;
using Isleep2late.Files.Views;

namespace Isleep2late.Files;

[Application]
public class MainApplication : MauiApplication
{
	public const string LogTag = "is2l-dev-kit";

	public MainApplication(IntPtr handle, JniHandleOwnership ownership) : base(handle, ownership)
	{
	}

	protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();

	public override void OnCreate()
	{
		Ui.Failed = static (what, ex) => global::Android.Util.Log.Warn(LogTag, $"{what}: {ex}");
		AndroidEnvironment.UnhandledExceptionRaiser += static (_, e) =>
		{
			global::Android.Util.Log.Error(LogTag, $"A panel ran into a problem and the step was dropped: {e.Exception}");
			FramePhone.Say($"A panel ran into a problem and the step was dropped: {e.Exception.GetType().Name}: {e.Exception.Message}");
			e.Handled = true;
		};
		TaskScheduler.UnobservedTaskException += static (_, e) =>
		{
			global::Android.Util.Log.Warn(LogTag, $"Unobserved task exception: {e.Exception}");
			e.SetObserved();
		};
		base.OnCreate();
	}
}
