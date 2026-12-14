namespace Isleep2late.Files.Views;

public static partial class Ui
{
	private static readonly Dictionary<View, (View Card, TaskCompletionSource<string?> Done)> openAsks = [];

	public static Task<string?> ChooseAsync(View anchor, string title, string? message, string? cancel, params string[] options)
	{
		ArgumentNullException.ThrowIfNull(anchor);
		if (ChoosesAsSheet || InlineSlot(anchor) is not { } slot)
			return ModalChooseAsync(title, message, cancel, options);
		var card = AskCard(title, message);
		var done = OpenAsk(anchor, card);
		AddChoices(card, anchor, cancel, options);
		Show(slot, anchor, card);
		return done;
	}

	public static Task<string?> ChooseInPlaceAsync(View anchor, string title, string message, string? cancel, params string[] options)
	{
		ArgumentNullException.ThrowIfNull(anchor);
		if (InlineSlot(anchor) is not { } slot)
			return ModalChooseAsync(title, message, cancel, options);
		var card = AskCard(title, message);
		var done = OpenAsk(anchor, card);
		AddChoices(card, anchor, cancel, options);
		Show(slot, anchor, card);
		return done;
	}

	private static void AddChoices(VerticalStackLayout card, View anchor, string? cancel, string[] options)
	{
		foreach (var option in options)
		{
			var button = Action(option, Accent);
			button.Clicked += (_, _) => CloseAsk(anchor, option);
			card.Add(button);
		}
		if (cancel is not null)
		{
			var back = Action(cancel, SurfaceAlt);
			back.Clicked += (_, _) => CloseAsk(anchor, null);
			card.Add(back);
		}
	}

	public static bool ChoosesAsSheet => OperatingSystem.IsAndroid();

	public static async Task<bool> ConfirmAsync(View anchor, string title, string message, string accept, string cancel) =>
		await ChooseAsync(anchor, title, message, null, accept, cancel) == accept;

	public static Task NoticeAsync(View anchor, string title, string message, string ok) =>
		ChooseAsync(anchor, title, message, null, ok);

	public static Task<string?> PromptAsync(View anchor, string title, string message, string accept, string cancel, string initial, string? placeholder = null)
	{
		ArgumentNullException.ThrowIfNull(anchor);
		if (InlineSlot(anchor) is not { } slot)
			return Application.Current?.Windows.FirstOrDefault()?.Page is { } page
				? ModalPromptAsync(page, title, message, accept, cancel, initial)
				: Task.FromResult<string?>(null);
		var card = AskCard(title, message);
		var done = OpenAsk(anchor, card);
		var field = new Entry { Text = initial, Placeholder = placeholder, FontSize = 14, TextColor = Text, BackgroundColor = Surface };
		card.Add(field);
		var row = new Grid { ColumnSpacing = 6, ColumnDefinitions = [new(GridLength.Star), new(GridLength.Star)] };
		var ok = Action(accept, Accent);
		ok.Clicked += (_, _) => CloseAsk(anchor, field.Text ?? "");
		var back = Action(cancel, SurfaceAlt);
		back.Clicked += (_, _) => CloseAsk(anchor, null);
		field.Completed += (_, _) => CloseAsk(anchor, field.Text ?? "");
		row.Add(ok, 0);
		row.Add(back, 1);
		card.Add(row);
		Show(slot, anchor, card);
		return done;
	}

	public static async Task<string?> ModalChooseAsync(string title, string? message, string? cancel, params string[] options)
	{
		if (Application.Current?.Windows.FirstOrDefault()?.Page is not { } page)
			return null;
		if (options.Length == 1 && message is not null)
		{
			await page.DisplayAlertAsync(title, message, options[0]);
			return options[0];
		}
		if (options.Length == 2 && message is not null && cancel is null)
			return await page.DisplayAlertAsync(title, message, options[0], options[1]) ? options[0] : options[1];
		return await page.DisplayActionSheetAsync(message is null ? title : $"{title}\n{message}", cancel, null, options);
	}

	public static async Task<string?> ModalPromptAsync(Page page, string title, string message, string accept, string cancel, string initial)
	{
		ArgumentNullException.ThrowIfNull(page);
		return await page.DisplayPromptAsync(title, message, accept, cancel, initialValue: initial);
	}

	private static VerticalStackLayout AskCard(string title, string? message)
	{
		var card = new VerticalStackLayout { Spacing = 6, Padding = new Thickness(10, 8), BackgroundColor = SurfaceAlt };
		card.Add(new Label { Text = title, FontSize = 13, FontAttributes = FontAttributes.Bold, TextColor = Text, LineBreakMode = LineBreakMode.WordWrap });
		if (!string.IsNullOrEmpty(message))
			card.Add(Caption(message));
		return card;
	}

	private static void Show((Layout Stack, int Index) slot, View anchor, View card)
	{
		slot.Stack.Insert(slot.Index + 1, card);
		BringIntoView(card);
		card.ParentChanged += (_, _) =>
		{
			if (card.Parent is null && openAsks.TryGetValue(anchor, out var open) && ReferenceEquals(open.Card, card))
				CloseAsk(anchor, null);
		};
	}

	private static void BringIntoView(View card)
	{
		Element? parent = card.Parent;
		while (parent is not null and not ScrollView and not Page)
			parent = parent.Parent;
		if (parent is not ScrollView scroll)
			return;
		card.Dispatcher.Dispatch(async () =>
		{
			try
			{
				await scroll.ScrollToAsync(card, ScrollToPosition.MakeVisible, true);
			}
			catch (Exception)
			{
			}
		});
	}

	private static Task<string?> OpenAsk(View anchor, View card)
	{
		CloseAsk(anchor, null);
		var done = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
		openAsks[anchor] = (card, done);
		return done.Task;
	}

	private static void CloseAsk(View anchor, string? answer)
	{
		if (!openAsks.Remove(anchor, out var open))
			return;
		if (open.Card.Parent is Layout parent)
			parent.Remove(open.Card);
		open.Done.TrySetResult(answer);
	}

	private static (Layout Stack, int Index)? InlineSlot(View anchor)
	{
		if (OffScreen(anchor))
			return null;
		Element child = anchor;
		for (var parent = anchor.Parent; parent is not null and not Page; child = parent, parent = parent.Parent)
		{
			if (parent is VerticalStackLayout stack && child is IView view && stack.IndexOf(view) is var index and >= 0)
				return (stack, index);
		}
		return null;
	}

	private static bool OffScreen(Element anchor)
	{
		var root = anchor;
		while (root is not Page && root.Parent is { } up)
			root = up;
		return root is not Page && root.Handler is null;
	}
}
