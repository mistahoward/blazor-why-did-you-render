using System.Collections.Concurrent;
using System.Diagnostics;
using Blazor.WhyDidYouRender.PackageTests;
using Microsoft.Playwright;

namespace Blazor.WhyDidYouRender.PublishTests;

/// <summary>
/// Tracked pages in a trimmed standalone WebAssembly app, opened in Chromium. Only on .NET 10: what can go wrong here is
/// what the trimmer keeps of the library, and that's the same on each.
/// </summary>
[Collection(nameof(PublishedApps))]
public class TrackedPageTests(PackedLibraries packages)
{
	// Requests to it never leave the browser: the test answers them from the published files.
	private const string Address = "http://localhost/";

	private const string KnownWrong = "avoidable";

	/// <summary>
	/// An address where the page has the marker a Blazor Web App's server writes for an interactive component. Blazor then finds
	/// the component by its name, and the trimmer never saw the server's markup.
	/// </summary>
	private const string ByName = "ByName/";

	/// <summary>
	/// What the render after a click is called. It shows something new each time, so "avoidable" is wrong. Where it's that,
	/// it's a known limit: the trimmer removed the property that only the tracker reads. docs/how-it-works.md has it under
	/// "Trimmed apps and Native AOT", with the ways out that the pages after those try. The ones on their own are the app's, which
	/// the docs say aren't affected.
	/// </summary>
	internal static readonly Dictionary<string, string> Verdicts = new()
	{
		["Direct"] = "necessary",
		["ThroughBase"] = "necessary",
		["HostsTracker"] = "necessary",
		["IgnoredFromTrimmedLibrary"] = KnownWrong,
		["StaticFromTrimmedLibrary"] = KnownWrong,
		["HttpClientFromTrimmedLibrary"] = KnownWrong,
		["IgnoredFromKeptLibrary"] = "necessary",
		["StaticFromKeptLibrary"] = "necessary",
		["IgnoredWithKeptProperty"] = "necessary",
		["StaticWithKeptProperty"] = "necessary",
		["IgnoredWithShownProperty"] = "necessary",
		["StaticWithShownProperty"] = "necessary",
		["IgnoredOnItsOwn"] = "necessary",
		["StaticOnItsOwn"] = "necessary",
		["Dynamic/DynamicFromTrimmedLibrary"] = KnownWrong,
		["Dynamic/DynamicFromKeptLibrary"] = "necessary",
		["Dynamic/DynamicWithKeptProperty"] = "necessary",
		["Dynamic/DynamicWithShownProperty"] = "necessary",
		["Dynamic/DynamicOnItsOwn"] = "necessary",
		["Dynamic/DynamicThroughOwnBase"] = "necessary",
		["Dynamic/AsLayoutFromTrimmedLibrary"] = KnownWrong,
		[$"{ByName}ByNameFromTrimmedLibrary"] = KnownWrong,
		[$"{ByName}ByNameThroughOwnBase"] = "necessary",
	};

	[Theory]
	[InlineData("partial")]
	[InlineData("full")]
	public async Task Every_page_renders_handles_a_click_and_is_reported(string trimMode)
	{
		var published = await PublishedApps.PublishAsync(packages, "TrackedPages", "net10.0", $"-p:TrimMode={trimMode}");
		await PublishedApps.AssertNoTrimWarningFromTheLibraryAsync("TrackedPages", "net10.0", $"-p:TrimMode={trimMode}");
		using var playwright = await Playwright.CreateAsync();
		await using var browser = await LaunchAsync(playwright, trimMode);

		var visits = await ClickEveryPageAsync(browser, new(trimMode, published), Verdicts);

		var problems = visits.SelectMany(visit => visit.Problems).ToList();
		Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
	}

	/// <param name="playwright">What starts the browser.</param>
	/// <param name="variant">How the app was published, for messages and file names. An earlier run's traces of it are deleted.</param>
	internal static async Task<IBrowser> LaunchAsync(IPlaywright playwright, string variant)
	{
		foreach (var old in Directory.EnumerateFiles(PublishedApps.LogPath(""), $"*-{variant}.trace.zip"))
			File.Delete(old);
		Assert.Equal(0, Microsoft.Playwright.Program.Main(["install", "chromium"]));
		return await playwright.Chromium.LaunchAsync();
	}

	internal static async Task<PageVisit[]> ClickEveryPageAsync(IBrowser browser, AppToOpen app, Dictionary<string, string> verdicts)
	{
		// Each page starts a WebAssembly app of its own. On a CI runner, all of them at once are too slow to start in time.
		using var turns = new SemaphoreSlim(Math.Max(1, Environment.ProcessorCount / 2));
		return await Task.WhenAll(
			verdicts.Select(async page =>
			{
				await turns.WaitAsync();
				try
				{
					return await ClickPageAsync(browser, app, page.Key, page.Value);
				}
				finally
				{
					turns.Release();
				}
			})
		);
	}

	internal static async Task<PageVisit> ClickPageAsync(IBrowser browser, AppToOpen app, string address, string verdict)
	{
		// The script draws an avoidable render's reason as a warning.
		var expectedWarning = verdict == KnownWrong ? "nothing it tracks changed since the last render" : null;
		var visit = await VisitAsync(browser, app, address, $"count a click and report it as {verdict}", ClickAsync, expectedWarning);
		if (!visit.Problems.IsEmpty && verdict == KnownWrong)
			visit.Problems.Enqueue(
				$"/{address} ({app.Variant}) is there for a wrong \"avoidable\". If it's called necessary now, that limit is gone: take it out of "
					+ "\"Trimmed apps and Native AOT\" in docs/how-it-works.md, and expect \"necessary\" here."
			);
		return visit;

		async Task ClickAsync(IPage page)
		{
			// The render after the click.
			await page.RunAndWaitForConsoleMessageAsync(
				() => page.GetByRole(AriaRole.Button, new() { Name = "Count: 0" }).ClickAsync(),
				new() { Predicate = message => message.Text.Contains($"{NameIn(address)} render #2") && message.Text.Contains(verdict) }
			);
			await page.GetByRole(AriaRole.Button, new() { Name = "Count: 1" }).WaitForAsync();
		}
	}

	/// <summary>Opens the page in a browser context of its own, and keeps a trace of it if there's a problem.</summary>
	internal static async Task<PageVisit> VisitAsync(
		IBrowser browser,
		AppToOpen app,
		string address,
		string expectation,
		Func<IPage, Task> use,
		string? expectedWarning = null
	)
	{
		var which = $"/{address} ({app.Variant})";
		await using var context = await browser.NewContextAsync();
		// An app compiled with AOT is several times the size, which a CI runner's browser needs longer to load.
		context.SetDefaultTimeout(app.Variant.EndsWith(WebAssemblyAotTests.Aot, StringComparison.Ordinal) ? 60_000 : 15_000);
		if (app.Server is null)
			await context.RouteAsync("**/*", route => route.FulfillAsync(FileFor(route.Request.Url, app)));
		await context.Tracing.StartAsync(new() { Screenshots = true, Snapshots = true });
		var page = await context.NewPageAsync();
		var visit = new PageVisit(address, which, [], []);
		var clock = Stopwatch.StartNew();
		page.PageError += (_, error) => visit.Problems.Enqueue($"{which} threw: {error}");
		page.Console += (_, message) =>
		{
			visit.Console.Enqueue(new(clock.ElapsedMilliseconds, message.Type, message.Text));
			var isExpected = expectedWarning is not null && message.Text.Contains(expectedWarning);
			if (message.Type is "error" or "warning" && !isExpected)
				visit.Problems.Enqueue($"{which} logged: {message.Text} ({message.Location})");
		};

		try
		{
			await page.GotoAsync((app.Server ?? Address) + address);
			await use(page);
		}
		catch (Exception exception) when (exception is TimeoutException or PlaywrightException)
		{
			var shown = string.Join(Environment.NewLine, visit.Console.Select(line => $"  {line}"));
			visit.Problems.Enqueue(
				$"{which} didn't {expectation}: {exception.Message}{Environment.NewLine}Its console:{Environment.NewLine}{shown}"
			);
		}

		var trace = PublishedApps.LogPath($"{NameIn(address)}-{app.Variant}.trace.zip");
		await context.Tracing.StopAsync(new() { Path = !visit.Problems.IsEmpty ? trace : null });
		return visit;
	}

	internal static string NameIn(string address) => address[(address.LastIndexOf('/') + 1)..];

	/// <summary>W10= is an empty list in base64: the component gets no parameters.</summary>
	private static string MarkerFor(string component) =>
		$$"""<!--Blazor:{"type":"webassembly","assembly":"TrackedPages","typeName":"TrackedPages.{{component}}","parameterDefinitions":"W10=","parameterValues":"W10="}-->""";

	/// <summary>A path without an extension is one of the app's routes. A file that isn't there is a 404, which the console names.</summary>
	private static RouteFulfillOptions FileFor(string url, AppToOpen app)
	{
		var files = Path.Combine(app.Published, "wwwroot");
		var file = Path.Combine(files, Uri.UnescapeDataString(new Uri(url).AbsolutePath).TrimStart('/'));
		if (!Path.HasExtension(file))
			file = Path.Combine(files, app.Index);
		if (!File.Exists(file))
			return new() { Status = 404 };
		var address = new Uri(url).AbsolutePath.TrimStart('/');
		if (address.StartsWith(ByName, StringComparison.Ordinal))
			return new()
			{
				Body = File.ReadAllText(file).Replace("<body>", $"<body>{MarkerFor(address[ByName.Length..])}"),
				ContentType = "text/html",
			};
		return new()
		{
			Path = file,
			// Playwright doesn't know this one, and Blazor warns about any other. Null leaves the rest to Playwright.
			ContentType = file.EndsWith(".wasm", StringComparison.Ordinal) ? "application/wasm" : null,
		};
	}
}

/// <param name="Variant">How it was published, for messages and file names.</param>
/// <param name="Published">The folder it was published to.</param>
/// <param name="Server">The address it's served at, or null if the browser gets the published files from the test.</param>
/// <param name="Index">The page that starts it, if the test serves it.</param>
internal sealed record AppToOpen(string Variant, string Published, string? Server = null, string Index = "index.html");

/// <summary>The page can still add to the queues while the test reads them, like after a timeout.</summary>
/// <param name="Address">The page's, without the host.</param>
/// <param name="Which">The page and how the app was published, for people.</param>
/// <param name="Problems">What was wrong, in words for a failed test.</param>
/// <param name="Console">Everything the browser's console showed, in order.</param>
internal sealed record PageVisit(string Address, string Which, ConcurrentQueue<string> Problems, ConcurrentQueue<ConsoleLine> Console);

/// <param name="Milliseconds">Since the test started to open the page.</param>
/// <param name="Type">The console method's, like "log" or "warning".</param>
/// <param name="Text">What it showed.</param>
internal sealed record ConsoleLine(long Milliseconds, string Type, string Text)
{
	public override string ToString() => $"{Milliseconds} ms, {Type}: {Text}";
}
