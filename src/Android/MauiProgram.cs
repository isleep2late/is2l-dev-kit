using Isleep2late.Files.Views;

namespace Isleep2late.Files;

public static class MauiProgram
{
	public static MauiApp CreateMauiApp()
	{
		FramePhone.Start();
		var builder = MauiApp.CreateBuilder();
		builder.UseMauiApp<App>();
		return builder.Build();
	}
}
