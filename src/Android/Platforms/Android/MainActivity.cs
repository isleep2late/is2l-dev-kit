using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Isleep2late.Files.Platforms.Android;

namespace Isleep2late.Files;

[Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, Exported = true, LaunchMode = LaunchMode.SingleTop,
	ResizeableActivity = true,
	ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode |
		ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density |
		ConfigChanges.Keyboard | ConfigChanges.KeyboardHidden | ConfigChanges.Navigation |
		ConfigChanges.LayoutDirection | ConfigChanges.FontScale)]
[IntentFilter(new[] { Intent.ActionView }, Categories = new[] { Intent.CategoryDefault, Intent.CategoryOpenable }, DataSchemes = new[] { "content", "file" }, Label = "IS2L Dev Kit",
	DataMimeTypes = new[] { "application/x-is2lplug", "application/octet-stream" })]
[IntentFilter(new[] { Intent.ActionView }, Categories = new[] { Intent.CategoryDefault, Intent.CategoryOpenable }, DataSchemes = new[] { "content", "file" }, DataHost = "*", DataMimeType = "*/*", Label = "IS2L Dev Kit",
	DataPathSuffixes = new[] { ".is2lplug", ".IS2LPLUG" },
	DataPathPatterns = new[] { ".*\\\\.is2lplug", ".*\\\\..*\\\\.is2lplug", ".*\\\\..*\\\\..*\\\\.is2lplug" })]
public class MainActivity : MauiAppCompatActivity
{
	internal static MainActivity? Live { get; private set; }

	protected override void OnCreate(Bundle? savedInstanceState)
	{
		base.OnCreate(savedInstanceState);
		Live = this;
		IncomingPlugins.Handle(Intent);
	}

	protected override void OnDestroy()
	{
		if (ReferenceEquals(Live, this))
			Live = null;
		base.OnDestroy();
	}

	protected override void OnNewIntent(Intent? intent)
	{
		base.OnNewIntent(intent);
		IncomingPlugins.Handle(intent);
	}

	protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
	{
		if (!SafBridge.Handle(requestCode, resultCode, data))
			base.OnActivityResult(requestCode, resultCode, data);
	}
}
