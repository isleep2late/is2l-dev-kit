using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Isleep2late.Files.Services.Plugins;

namespace Isleep2late.Files.Desktop;

public sealed class PluginConsentWindow : Window
{
	private readonly TaskCompletionSource<ConsentAnswer> answer = new();
	private readonly Dictionary<string, CheckBox> boxes = new(StringComparer.Ordinal);

	private PluginConsentWindow(Window? owner, ConsentRequest request)
	{
		EditorUi.Frame(this, owner, "Plug-in permissions", 560, 480);
		var root = EditorUi.Stack(8);
		root.Margin = new Thickness(16);
		root.Children.Add(EditorUi.Heading(request.Title));
		foreach (var item in request.Items)
		{
			var box = EditorUi.Flag(item.Text, true);
			box.IsEnabled = item.CanWithhold;
			boxes[item.Permission] = box;
			root.Children.Add(box);
		}
		foreach (var w in request.Warnings)
			root.Children.Add(new TextBlock { Text = w, Foreground = EditorUi.Amber, TextWrapping = Avalonia.Media.TextWrapping.Wrap });
		root.Children.Add(EditorUi.Caption(request.Footer));
		root.Children.Add(EditorUi.Buttons(
			EditorUi.Act(PluginConsent.ApproveButton, () => Finish(new ConsentAnswer(true, boxes.Where(b => b.Value.IsChecked != true).Select(b => b.Key).ToHashSet(StringComparer.Ordinal))), EditorUi.Good),
			EditorUi.Act(PluginConsent.DeclineButton, () => Finish(ConsentAnswer.No))));
		Content = EditorUi.Scroll(root);
		Closed += (_, _) => answer.TrySetResult(ConsentAnswer.No);
	}

	private void Finish(ConsentAnswer a)
	{
		answer.TrySetResult(a);
		Close();
	}

	public static Task<ConsentAnswer> AskAsync(Window? owner, ConsentRequest request) =>
		Dispatcher.UIThread.InvokeAsync(async () =>
		{
			var w = new PluginConsentWindow(owner, request);
			if (owner is not null)
				w.Show(owner);
			else
				w.Show();
			return await w.answer.Task;
		});

	public static Task<bool> ConfirmLaunchAsync(Window? owner, string question) =>
		Dispatcher.UIThread.InvokeAsync(async () =>
		{
			var done = new TaskCompletionSource<bool>();
			var w = new Window();
			EditorUi.Frame(w, owner, "Run a program?", 620, 340);
			var root = EditorUi.Stack(8);
			root.Margin = new Thickness(16);
			root.Children.Add(new SelectableTextBlock { Text = question, Foreground = EditorUi.Ink, TextWrapping = Avalonia.Media.TextWrapping.Wrap });
			root.Children.Add(EditorUi.Buttons(
				EditorUi.Act(PluginConsent.LaunchYes, () => { done.TrySetResult(true); w.Close(); }, EditorUi.Amber),
				EditorUi.Act(PluginConsent.LaunchNo, () => { done.TrySetResult(false); w.Close(); })));
			w.Content = EditorUi.Scroll(root);
			w.Closed += (_, _) => done.TrySetResult(false);
			if (owner is not null)
				w.Show(owner);
			else
				w.Show();
			return await done.Task;
		});

	public static async Task<string?> AskPendingAsync(Window? owner, PluginRegistry registry, PluginConsent consent)
	{
		var lines = new List<string>();
		foreach (var p in consent.Pending(registry.Store.Installed()))
		{
			var a = await AskAsync(owner, PluginConsent.Request(p.Manifest, p.Signature, registry.Head));
			if (consent.Record(p.Manifest, a) is { } failed)
				lines.Add(failed);
			lines.Add(a.Approved ? $"{p.Manifest.Name}: permissions allowed.{PluginStore.RestartSentence}" : $"{p.Manifest.Name}: permissions not allowed; it runs without them.");
		}
		return lines.Count == 0 ? null : string.Join(Environment.NewLine, lines);
	}
}
