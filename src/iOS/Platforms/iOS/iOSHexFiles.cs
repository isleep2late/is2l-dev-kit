using Foundation;
using Isleep2late.Files.Services.HexTool;
using UIKit;
using UniformTypeIdentifiers;

namespace Isleep2late.Files.Platforms.iOS;

public sealed class iOSHexFiles : IHexFiles
{
	private static PickerSession? open;

	public async Task<HexPickedFile?> PickAsync()
	{
		if (await ShowAsync(() => new UIDocumentPickerViewController([UTTypes.Item], false)) is not { } url)
			return null;
		return await Task.Run(() => Describe(url));
	}

	public Stream OpenRead(HexPickedFile file) => ScopedFiles.OpenRead(Location(file));

	public void WriteExact(HexPickedFile file, string sourcePath) => ScopedFiles.Write(Location(file), path =>
	{
		using var input = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20);
		using var output = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.Read, 1 << 20);
		input.CopyTo(output, 1 << 20);
		output.SetLength(output.Position);
		output.Flush(true);
	});

	public async Task<string?> ExportAsync(string sourcePath, string suggestedName)
	{
		var name = Path.GetFileName(suggestedName);
		var folder = Path.Combine(FileSystem.CacheDirectory, "hexeditor", "export-" + Guid.NewGuid().ToString("N")[..8]);
		var source = Path.Combine(folder, name.Length == 0 ? "file.bin" : name);
		try
		{
			await Task.Run(() =>
			{
				Directory.CreateDirectory(folder);
				File.Copy(sourcePath, source);
			});
			var url = await ShowAsync(() => new UIDocumentPickerViewController([NSUrl.FromFilename(source)], true));
			return url is null ? null : url.LastPathComponent ?? name;
		}
		finally
		{
			try
			{
				Directory.Delete(folder, true);
			}
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
			{
			}
		}
	}

	private static HexPickedFile Describe(NSUrl url)
	{
		var scoped = url.StartAccessingSecurityScopedResource();
		try
		{
			var name = url.LastPathComponent ?? "file";
			var bookmark = url.CreateBookmarkData(NSUrlBookmarkCreationOptions.MinimalBookmark, [], null, out var error);
			if (bookmark is null)
				throw new IOException($"{name} could not be opened ({error?.LocalizedDescription ?? "the system gave no lasting access to it"}).");
			long? length = url.Path is { } path && File.Exists(path) ? new FileInfo(path).Length : null;
			return new HexPickedFile(name, bookmark.GetBase64EncodedString(NSDataBase64EncodingOptions.None), length);
		}
		finally
		{
			if (scoped)
				url.StopAccessingSecurityScopedResource();
		}
	}

	private static NSUrl Location(HexPickedFile file)
	{
		using var data = new NSData(file.Token, NSDataBase64DecodingOptions.None);
		return NSUrl.FromBookmarkData(data, 0, null, out _, out var error)
			?? throw new IOException($"{file.Name} could not be found again ({error?.LocalizedDescription ?? "it was moved or deleted"}).");
	}

	private static Task<NSUrl?> ShowAsync(Func<UIDocumentPickerViewController> make) => MainThread.InvokeOnMainThreadAsync(async () =>
	{
		var owner = Platform.GetCurrentUIViewController() ?? throw new InvalidOperationException("There is no window to show the file picker in.");
		open?.Finish(null);
		var session = new PickerSession(make());
		open = session;
		try
		{
			owner.PresentViewController(session.Picker, true, null);
			return await session.Task;
		}
		finally
		{
			if (ReferenceEquals(open, session))
				open = null;
		}
	});

	private sealed class PickerSession : UIDocumentPickerDelegate
	{
		private readonly TaskCompletionSource<NSUrl?> done = new(TaskCreationOptions.RunContinuationsAsynchronously);
		private readonly Dismissed dismissed;

		public PickerSession(UIDocumentPickerViewController picker)
		{
			Picker = picker;
			dismissed = new Dismissed(this);
			picker.AllowsMultipleSelection = false;
			picker.Delegate = this;
			if (picker.PresentationController is { } presentation)
				presentation.Delegate = dismissed;
		}

		public UIDocumentPickerViewController Picker { get; }

		public Task<NSUrl?> Task => done.Task;

		public void Finish(NSUrl? url) => done.TrySetResult(url);

		public override void DidPickDocument(UIDocumentPickerViewController controller, NSUrl[] urls) => Finish(urls.FirstOrDefault());

		public override void WasCancelled(UIDocumentPickerViewController controller) => Finish(null);

		private sealed class Dismissed(PickerSession owner) : UIAdaptivePresentationControllerDelegate
		{
			public override void DidDismiss(UIPresentationController presentationController) => owner.Finish(null);
		}
	}
}
