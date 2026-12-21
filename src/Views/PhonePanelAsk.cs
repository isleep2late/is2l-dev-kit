using Is2l.Host;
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

	public static View ViewOf(LoadedPanel panel, IPanelProvider provider) =>
		new PhonePanelView(provider, new PanelHead(PluginRegistry.CurrentHead, new PhonePanelAsk(FramePhone.Say), PhonePanelView.Post) { Log = line => FramePhone.Say($"{panel.PluginName}: {line}") }) { Padding = 16 };

	public async Task<bool> Confirm(string title, string text, string yes, string no) => await Ui.ModalChooseAsync(title, text, null, yes, no) == yes;

	public Task<string?> Prompt(string title, string text, string initial) =>
		Application.Current?.Windows.FirstOrDefault()?.Page is { } page ? Ui.ModalPromptAsync(page, title, text, "OK", "Cancel", initial) : Task.FromResult<string?>(null);

	public async Task<IReadOnlyList<IPanelFile>> PickFiles(string title, IReadOnlyList<string> patterns, bool many)
	{
		if (many)
			return (await FilePicker.Default.PickMultipleAsync(new PickOptions { PickerTitle = title })).OfType<FileResult>().Select(f => (IPanelFile) new Picked(f)).ToList();
		return await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = title }) is { } file ? [new Picked(file)] : [];
	}

	public Task<string?> PickFolder(string title)
	{
		Status("This app cannot offer a folder choice on this device.");
		return Task.FromResult<string?>(null);
	}

	public void Status(string line) => MainThread.BeginInvokeOnMainThread(() => status(line));
}
