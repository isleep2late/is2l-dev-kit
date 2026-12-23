using Is2l.Host;
using Isleep2late.Files.Services;
using Isleep2late.Files.Services.Plugins;
using Isleep2late.Render;

namespace Isleep2late.Files.Views;

public sealed class PhonePanelAsk(Action<string> status) : IPanelAsk
{
	private sealed class Picked(FileResult file) : IPanelFile
	{
		public string Name => file.FileName;

		public long? Length => null;

		public Task<Stream> OpenAsync(CancellationToken token) => file.OpenReadAsync();
	}

	public static View ViewOf(LoadedPanel panel, IPanelProvider provider) => new PhonePanelView(provider, HeadOf(panel)) { Padding = 16 };

	private static PanelHead HeadOf(LoadedPanel panel)
	{
		PanelHead? head = null;
		return head = new PanelHead(PluginRegistry.CurrentHead, new PhonePanelAsk(FramePhone.Say), PhonePanelView.Post)
		{
			Log = line => FramePhone.Say($"{panel.PluginName}: {line}"),
			Pictures = PanelPictureFiles.Of(panel),
			Secrets = PanelSecretMemory.For(panel.PluginId),
			Natives = KitNatives.Own,
			Open = opening => PhonePanelView.OpenPage(opening, head!),
		};
	}

	public async Task<bool> Confirm(string title, string text, string yes, string no) => await Ui.ModalChooseAsync(title, text, null, yes, no) == yes;

	public Task<string?> Prompt(string title, string text, string initial) =>
		Application.Current?.Windows.FirstOrDefault()?.Page is { } page ? Ui.ModalPromptAsync(page, title, text, "OK", "Cancel", initial) : Task.FromResult<string?>(null);

	public async Task<IReadOnlyList<IPanelFile>> PickFiles(string title, IReadOnlyList<string> patterns, bool many) =>
		(await PhonePanelDialogs.PickFiles(title, patterns, many, Status)).Select(f => (IPanelFile) new Picked(f)).ToList();

	public Task<string?> PickFolder(string title)
	{
		Status("This app cannot offer a folder choice on this device.");
		return Task.FromResult<string?>(null);
	}

	public void Status(string line) => MainThread.BeginInvokeOnMainThread(() => status(line));

	public Task<int> Choose(string title, string text, IReadOnlyList<string> options) => PhonePanelDialogs.Choose(title, text, options);

	public Task Tell(string title, string text) => PhonePanelDialogs.Tell(title, text);

	public Task<bool> Copy(string text) => PhonePanelDialogs.Copy(text);

	public Task<string?> SaveFile(string title, string name, Func<Stream, CancellationToken, Task> write) =>
		PhonePanelDialogs.SaveAndShare(Path.Combine(AppPaths.UserFilesDirectory, "files", "exports"), title, name, write);

	public Task<bool> OpenLink(string address) => PhonePanelDialogs.OpenLink(address);
}
