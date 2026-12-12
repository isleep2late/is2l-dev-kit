using Isleep2late.Files.Services;

namespace Isleep2late.Files;

public sealed class App : Application
{
	protected override Window CreateWindow(IActivationState? activationState) =>
		new(new AppShell()) { Title = HostInfo.ProductName };
}
