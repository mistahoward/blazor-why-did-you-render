using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Microsoft.Playwright;

namespace Blazor.WhyDidYouRender.E2E;

/// <summary>
/// Base for every E2E test: a fresh browser context and page per test, with the page's errors and
/// console messages collected, and a Playwright trace saved when the test fails.
/// </summary>
public abstract class E2ETest(E2EAppFixture app) : IAsyncLifetime
{
	protected const string WhyDidYouRenderLogCategoryPrefix = "Blazor.WhyDidYouRender";

	protected const string WhyDidYouRenderRenderCategory = "Blazor.WhyDidYouRender.Renders";

	/// <summary>What the library's script starts every console message with.</summary>
	protected const string ConsolePrefix = "[WhyDidYouRender]";

	/// <summary>Every interactive render mode, for tests that run in each. See <see cref="ExpectedRenderer"/>.</summary>
	public static TheoryData<string> InteractiveModes => ["server", "wasm", "auto", "auto-cached"];

	/// <summary>
	/// How WebAssembly's console logger writes an entry at Warning or above, such as
	/// "warn: Blazor.WhyDidYouRender[1202]" and the message on the next line.
	/// </summary>
	private static readonly Regex WebAssemblyLogLine = new(@"^(warn|fail|crit): (?<category>[^\s\[]+)\[\d+\]\s.*", RegexOptions.Singleline);

	private readonly ConcurrentQueue<string> _pageErrors = new();
	private readonly ConcurrentQueue<ConsoleEntry> _consoleMessages = new();
	private readonly ConcurrentQueue<ConsoleEntry> _warmUpConsoleMessages = new();
	private readonly List<IPage> _pages = [];

	private IBrowserContext? _context;
	private bool _isTracing;

	protected E2EAppFixture App { get; } = app;

	protected IPage Page { get; private set; } = default!;

	protected IReadOnlyCollection<ConsoleEntry> ConsoleMessages => _consoleMessages;

	private IEnumerable<ConsoleEntry> AllConsoleMessages => _consoleMessages.Concat(_warmUpConsoleMessages);

	public async ValueTask InitializeAsync()
	{
		App.ServerLogs.Clear();

		_context = await App.Browser.NewContextAsync(new() { BaseURL = App.BaseAddress.ToString() });
		_context.SetDefaultTimeout(15_000);
		await _context.Tracing.StartAsync(new() { Screenshots = true, Snapshots = true });
		_isTracing = true;

		Page = await OpenWatchedPageAsync(_consoleMessages);
	}

	/// <summary>A new tab whose errors and console AssertNoErrorsAsync checks, with its console kept in <paramref name="console"/>.</summary>
	private async Task<IPage> OpenWatchedPageAsync(ConcurrentQueue<ConsoleEntry> console)
	{
		var page = await _context!.NewPageAsync();
		page.PageError += (_, error) => _pageErrors.Enqueue(error);
		page.Console += (_, message) => console.Enqueue(ConsoleEntry.From(message));
		_pages.Add(page);
		return page;
	}

	public async ValueTask DisposeAsync()
	{
		// When InitializeAsync failed part way, undo only what it got to, so its own exception is the one reported.
		if (_context is null)
			return;
		if (_isTracing)
		{
			// xUnit sets the test's result once the test method has finished, before this runs.
			var hasFailed = TestContext.Current.TestState?.Result is TestResult.Failed;
			await _context.Tracing.StopAsync(new() { Path = hasFailed ? TracePath() : null });
		}
		await _context.DisposeAsync();
	}

	/// <summary>
	/// Opens a scenario page, waits until Blazor has made it interactive (or rendered it statically),
	/// and checks the renderer that drew it is the one the mode asked for.
	/// </summary>
	protected async Task<ILocator> OpenScenarioAsync(string mode, string scenario, string query = "")
	{
		var isAutoCached = mode == "auto-cached";
		if (isAutoCached)
			await CacheWebAssemblyAsync();
		await Page.GotoAsync($"/e2e/{(isAutoCached ? "auto" : mode)}/{scenario}{query}");
		var isStatic = mode == "static";
		var frame = Page.Locator($"[data-scenario='{scenario}'][data-interactive='{(isStatic ? "false" : "true")}']");
		await Assertions.Expect(frame).ToBeVisibleAsync();

		Assert.Equal(ExpectedRenderer(mode), await frame.GetAttributeAsync("data-renderer"));
		return frame;
	}

	/// <summary>
	/// blazor.web.js gives Auto to WebAssembly only when localStorage says the runtime is already cached (its
	/// blazor-resource-hash entry), so "auto" on a fresh context is always Server, and "auto-cached" is Auto after
	/// a WebAssembly page has loaded in the same context.
	/// </summary>
	private static string ExpectedRenderer(string mode) =>
		mode switch
		{
			"static" => "Static",
			"server" => "Server",
			"wasm" => "WebAssembly",
			"auto" => "Server",
			"auto-cached" => "WebAssembly",
			_ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "Use static, server, wasm, auto or auto-cached."),
		};

	/// <summary>
	/// Loads a WebAssembly scenario in another tab of this test's context, which caches the runtime and records
	/// its hash in localStorage. Its console is kept apart from <see cref="ConsoleMessages"/>, so its renders don't
	/// count as the test's, and it stays open so AssertNoErrorsAsync checks it like the test's own page.
	/// </summary>
	private async Task CacheWebAssemblyAsync()
	{
		var page = await OpenWatchedPageAsync(_warmUpConsoleMessages);
		await page.GotoAsync("/e2e/wasm/counter");
		await Assertions.Expect(page.Locator("[data-scenario='counter'][data-interactive='true']")).ToBeVisibleAsync();
	}

	/// <summary>
	/// Every test ends here: in every tab the test opened, no uncaught page errors, no console errors, Blazor's
	/// error UI never shown, and nothing at Warning or above from the library in WebAssembly's console log or, when
	/// the log can be read, in the server log.
	/// </summary>
	protected Task AssertNoErrorsAsync() => AssertNoErrorsAsync(isExpected: _ => false);

	/// <summary>The same checks, for a test that breaks something on purpose and knows the console messages that causes.</summary>
	protected async Task AssertNoErrorsAsync(Func<ConsoleEntry, bool> isExpected)
	{
		foreach (var page in _pages)
			await Assertions.Expect(page.Locator("#blazor-error-ui")).ToBeHiddenAsync();
		Assert.Empty(_pageErrors);

		var consoleMessages = AllConsoleMessages.Where(m => !isExpected(m)).ToList();
		// Materialized so a failure prints what went wrong, not just that something did.
		var consoleErrors = consoleMessages.Where(m => m.Type == "error").Select(m => $"{m.Text} ({m.Location})").ToList();
		Assert.Empty(consoleErrors);

		var consoleLibraryProblems = consoleMessages
			.Select(m => WebAssemblyLogLine.Match(m.Text))
			.Where(match => match.Success && IsLibraryProblem(match.Groups["category"].Value))
			.Select(match => match.Value)
			.ToList();
		// Assert.Fail rather than Assert.Empty, which cuts each entry short and would hide the message.
		if (consoleLibraryProblems.Count > 0)
			Assert.Fail(
				$"The library logged problems in the browser console:{Environment.NewLine}{string.Join(Environment.NewLine, consoleLibraryProblems)}"
			);

		if (!App.CanReadServerLogs)
			return;
		var libraryProblems = App
			.ServerLogs.GetSnapshot()
			.Where(r => r.Level >= LogLevel.Warning && IsLibraryProblem(r.Category))
			.Select(r => $"{r.Level} {r.Category}: {r.Message}")
			.ToList();
		Assert.Empty(libraryProblems);
	}

	/// <summary>
	/// The library's own categories. Render entries (Blazor.WhyDidYouRender.Renders) are left out: an
	/// avoidable render logs as a warning on purpose, and that isn't a library problem.
	/// </summary>
	private static bool IsLibraryProblem(string? category) =>
		category?.StartsWith(WhyDidYouRenderLogCategoryPrefix, StringComparison.Ordinal) == true
		&& category != WhyDidYouRenderRenderCategory;

	/// <summary>
	/// Waits for the library's console group titled <paramref name="title"/> (such as "Counter render #2") and
	/// everything logged inside it, up to its groupEnd.
	/// </summary>
	protected Task<ConsoleGroup> WaitForGroupAsync(string title) => WaitForGroupAsync(ConsoleMessages, title);

	protected static async Task<ConsoleGroup> WaitForGroupAsync(IEnumerable<ConsoleEntry> messages, string title)
	{
		List<ShownConsoleMessage> shown = [];
		ConsoleGroup? group = null;
		await WaitUntilAsync(
			async () =>
			{
				shown = await ShowAsync(messages);
				var start = shown.FindIndex(m => IsGroup(m, title));
				var end = start < 0 ? -1 : shown.FindIndex(start, m => m.Type == "endGroup");
				group = end >= 0 ? new(shown[start], shown[(start + 1)..end]) : null;
				return group is not null;
			},
			() =>
				$"No complete console group \"{title}\". Saw:{Environment.NewLine}"
				+ string.Join(Environment.NewLine, shown.Select(m => $"{m.Type}: {m.Text}"))
		);
		return group!;
	}

	protected static Task WaitUntilAsync(Func<bool> condition, string waitingFor) =>
		WaitUntilAsync(() => Task.FromResult(condition()), () => $"Still waiting for {waitingFor}.");

	/// <summary>Checks <paramref name="condition"/> every 100 ms, and fails with <paramref name="failure"/>'s text after 15 seconds.</summary>
	protected static async Task WaitUntilAsync(Func<Task<bool>> condition, Func<string> failure)
	{
		var deadline = DateTime.UtcNow.AddSeconds(15);
		while (!await condition())
		{
			if (DateTime.UtcNow > deadline)
				Assert.Fail($"After 15 seconds: {failure()}");
			await Task.Delay(100, TestContext.Current.CancellationToken);
		}
	}

	/// <summary>How many of the library's console groups are titled <paramref name="title"/>.</summary>
	protected static async Task<int> CountGroupsAsync(IEnumerable<ConsoleEntry> messages, string title) =>
		(await ShowAsync(messages)).Count(m => IsGroup(m, title));

	/// <summary>Every message so far, as the browser's console shows it.</summary>
	protected static async Task<List<ShownConsoleMessage>> ShowAsync(IEnumerable<ConsoleEntry> messages)
	{
		var shown = new List<ShownConsoleMessage>();
		foreach (var message in messages.ToList())
			shown.Add(new(message.Type, await message.ShownTextAsync(), message));
		return shown;
	}

	private static bool IsGroup(ShownConsoleMessage message, string title) =>
		message.Type == "startGroupCollapsed" && message.Text.StartsWith($"{ConsolePrefix} {title} ", StringComparison.Ordinal);

	/// <summary>Whether the library's script printed <paramref name="message"/> as a console warning, such as the background-thread one.</summary>
	protected static bool IsLibraryConsoleWarning(ShownConsoleMessage message) =>
		message.Type == "warning" && message.Text.StartsWith(ConsolePrefix, StringComparison.Ordinal);

	private static string TracePath()
	{
		var testName = TestContext.Current.Test?.TestDisplayName ?? "unknown-test";
		var safeName = string.Concat(testName.Select(c => char.IsLetterOrDigit(c) ? c : '-'));
		return Path.Combine(AppContext.BaseDirectory, "playwright-traces", $"{safeName}.zip");
	}
}
