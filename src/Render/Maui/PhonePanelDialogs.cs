using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Is2l.Host;
using Isleep2late.Files.Services.Plugins;
using Isleep2late.Files.Views;

namespace Isleep2late.Render;

public static class PhonePanelDialogs
{
	private sealed class Question : ContentPage
	{
		private readonly TaskCompletionSource<int> done = new(TaskCreationOptions.RunContinuationsAsynchronously);
		private bool given;

		public Question(string title, string text, IReadOnlyList<string> options)
		{
			BackgroundColor = Ui.Bg;
			var stack = new VerticalStackLayout { Spacing = 10, Padding = new Thickness(20, 28) };
			stack.Add(new Label { Text = title, FontSize = 18, FontAttributes = FontAttributes.Bold, TextColor = Ui.Text, LineBreakMode = LineBreakMode.WordWrap });
			if (text.Length > 0)
				stack.Add(new Label { Text = text, FontSize = 14, TextColor = Ui.Text, LineBreakMode = LineBreakMode.WordWrap });
			for (var i = 0; i < options.Count; i++)
			{
				var choice = i;
				var button = Ui.Action(options[i]);
				button.LineBreakMode = LineBreakMode.WordWrap;
				button.Clicked += (_, _) => Give(choice);
				stack.Add(button);
			}
			Content = new ScrollView { Content = stack };
		}

		public Task<int> Answer => done.Task;

		private async void Give(int choice)
		{
			if (given)
				return;
			given = true;
			try
			{
				if (Navigation.ModalStack.Contains(this))
					await Navigation.PopModalAsync(false);
			}
			catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
			{
			}
			done.TrySetResult(choice);
		}

		protected override bool OnBackButtonPressed()
		{
			Give(HostPanels.Closed);
			return true;
		}

		protected override void OnDisappearing()
		{
			base.OnDisappearing();
			Dispatcher.Dispatch(() =>
			{
				if (given || Navigation.ModalStack.Contains(this))
					return;
				given = true;
				done.TrySetResult(HostPanels.Closed);
			});
		}
	}

	private static Page? Root => Application.Current?.Windows.FirstOrDefault()?.Page;

	public static Task<int> Choose(string title, string text, IReadOnlyList<string> options) => MainThread.InvokeOnMainThreadAsync(async () =>
	{
		if (Root is not { } root)
			return HostPanels.Closed;
		var page = new Question(title, text, options);
		await root.Navigation.PushModalAsync(page, false);
		return await page.Answer;
	});

	public static Task Tell(string title, string text) => MainThread.InvokeOnMainThreadAsync(async () =>
	{
		if (Root is { } root)
			await root.DisplayAlertAsync(title, text, "OK");
	});

	public static Task<bool> Copy(string text) => MainThread.InvokeOnMainThreadAsync(async () =>
	{
		await Clipboard.Default.SetTextAsync(text);
		return true;
	});

	public static Task<bool> OpenLink(string address) => MainThread.InvokeOnMainThreadAsync(async () =>
	{
		if (PanelAsks.Link(address) is not { } link)
			return false;
		try
		{
			return await Launcher.Default.OpenAsync(link);
		}
		catch (Exception)
		{
			return false;
		}
	});

	public static async Task<string?> SaveAndShare(string folder, string title, string name, Func<Stream, CancellationToken, Task> write)
	{
		Directory.CreateDirectory(folder);
		var path = Path.Combine(folder, PanelAsks.FileName(name));
		try
		{
			await using var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
			await write(stream, CancellationToken.None);
		}
		catch
		{
			try
			{
				File.Delete(path);
			}
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
			{
			}
			throw;
		}
		await MainThread.InvokeOnMainThreadAsync(async () =>
		{
			try
			{
				await Share.Default.RequestAsync(new ShareFileRequest { Title = title, File = new ShareFile(path) });
			}
			catch (Exception ex) when (ex is InvalidOperationException or FeatureNotSupportedException)
			{
			}
		});
		return path;
	}

	public static FilePickerFileType? Types(IReadOnlyList<string> patterns)
	{
		var ends = PanelAsks.Endings(patterns);
		if (ends.Count == 0)
			return null;
		IReadOnlyList<string> kinds = ["*/*"];
#if ANDROID
		var known = ends.Select(e => Android.Webkit.MimeTypeMap.Singleton?.GetMimeTypeFromExtension(e[1..].ToLowerInvariant())).ToList();
		if (known.All(k => !string.IsNullOrEmpty(k)))
			kinds = known.OfType<string>().Distinct(StringComparer.Ordinal).ToList();
#endif
		return new FilePickerFileType(new Dictionary<DevicePlatform, IEnumerable<string>>
		{
			[DevicePlatform.Android] = kinds,
			[DevicePlatform.iOS] = ["public.data"],
			[DevicePlatform.MacCatalyst] = ["public.data"],
			[DevicePlatform.WinUI] = ends,
		});
	}

	public static async Task<IReadOnlyList<FileResult>> PickFiles(string title, IReadOnlyList<string> patterns, bool many, Action<string> status)
	{
		var options = new PickOptions { PickerTitle = title, FileTypes = Types(patterns) };
		var picked = new List<FileResult>();
		if (many)
			picked.AddRange((await FilePicker.Default.PickMultipleAsync(options))?.OfType<FileResult>() ?? []);
		else if (await FilePicker.Default.PickAsync(options) is { } one)
			picked.Add(one);
		var taken = PanelAsks.Taken(picked, f => f.FileName, patterns, many, out var left);
		if (left is not null)
			status(left);
		return taken;
	}
}
