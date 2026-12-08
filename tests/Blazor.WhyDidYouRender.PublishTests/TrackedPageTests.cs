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
	private static readonly Dictionary<string, string> _verdicts = new()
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
		var traces = PublishedApps.LogPath("");
		foreach (var old in Directory.EnumerateFiles(traces, $"*{TraceSuffix(trimMode)}"))
			File.Delete(old);
		var published = await PublishedApps.PublishAsync(packages, "TrackedPages", "net10.0", $"-p:TrimMode={trimMode}");
		await PublishedApps.AssertNoTrimWarningFromTheLibraryAsync("TrackedPages", "net10.0", $"-p:TrimMode={trimMode}");
		Assert.Equal(0, Microsoft.Playwright.Program.Main(["install", "chromium"]));
		using var playwright = await Playwright.CreateAsync();
		await using var browser = await playwright.Chromium.LaunchAsync();

		var files = Path.Combine(published, "wwwroot");
		// Each page starts a WebAssembly app of its own. On a CI runner, all of them at once are too slow to start in time.
		using var turns = new SemaphoreSlim(Math.Max(1, Environment.ProcessorCount / 2));
		var found = await Task.WhenAll(
			_verdicts.Select(async page =>
			{
				await turns.WaitAsync();
				try
				{
					return await ProblemsOfAsync(page.Key, page.Value, trimMode, browser, files);
				}
				finally
				{
					turns.Release();
				}
			})
		);

		var problems = found.SelectMany(page => page).ToList();
		Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
	}

	private static string TraceSuffix(string trimMode) => $"-{trimMode}.trace.zip";

	private static async Task<List<string>> ProblemsOfAsync(string address, string verdict, string trimMode, IBrowser browser, string files)
	{
		var name = address[(address.LastIndexOf('/') + 1)..];
		var which = $"/{address} (TrimMode {trimMode})";
		await using var context = await browser.NewContextAsync();
		context.SetDefaultTimeout(15_000);
		await context.RouteAsync("**/*", route => route.FulfillAsync(FileFor(route.Request.Url, files)));
		await context.Tracing.StartAsync(new() { Screenshots = true, Snapshots = true });
		var page = await context.NewPageAsync();
		var problems = new List<string>();
		page.PageError += (_, error) => problems.Add($"{which} threw: {error}");
		page.Console += (_, message) =>
		{
			// The script draws an avoidable render's reason as a warning.
			var isTheReport = verdict == KnownWrong && message.Text.Contains("nothing it tracks changed since the last render");
			if (message.Type is "error" or "warning" && !isTheReport)
				problems.Add($"{which} logged: {message.Text} ({message.Location})");
		};

		try
		{
			await page.GotoAsync(Address + address);
			// The render after the click.
			await page.RunAndWaitForConsoleMessageAsync(
				() => page.GetByRole(AriaRole.Button, new() { Name = "Count: 0" }).ClickAsync(),
				new() { Predicate = message => message.Text.Contains($"{name} render #2") && message.Text.Contains(verdict) }
			);
			await page.GetByRole(AriaRole.Button, new() { Name = "Count: 1" }).WaitForAsync();
		}
		catch (Exception exception) when (exception is TimeoutException or PlaywrightException)
		{
			problems.Add($"{which} didn't render, count a click and report it as {verdict}: {exception.Message}");
			if (verdict == KnownWrong)
				problems.Add(
					$"{which} is there for a wrong \"avoidable\". If it's called necessary now, that limit is gone: take it out of "
						+ "\"Trimmed apps and Native AOT\" in docs/how-it-works.md, and expect \"necessary\" here."
				);
		}

		await context.Tracing.StopAsync(new() { Path = problems.Count > 0 ? PublishedApps.LogPath(name + TraceSuffix(trimMode)) : null });
		return problems;
	}

	/// <summary>W10= is an empty list in base64: the component gets no parameters.</summary>
	private static string MarkerFor(string component) =>
		$$"""<!--Blazor:{"type":"webassembly","assembly":"TrackedPages","typeName":"TrackedPages.{{component}}","parameterDefinitions":"W10=","parameterValues":"W10="}-->""";

	/// <summary>A path without an extension is one of the app's routes. A file that isn't there is a 404, which the console names.</summary>
	private static RouteFulfillOptions FileFor(string url, string files)
	{
		var file = Path.Combine(files, Uri.UnescapeDataString(new Uri(url).AbsolutePath).TrimStart('/'));
		if (!Path.HasExtension(file))
			file = Path.Combine(files, "index.html");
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
