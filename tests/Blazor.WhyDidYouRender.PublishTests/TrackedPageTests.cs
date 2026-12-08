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

		var problems = new List<string>();
		foreach (var page in new[] { "Direct", "ThroughBase", "HostsTracker" })
			problems.AddRange(await ProblemsOfAsync(page, trimMode, browser, Path.Combine(published, "wwwroot")));

		Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
	}

	private static string TraceSuffix(string trimMode) => $"-{trimMode}.trace.zip";

	private static async Task<List<string>> ProblemsOfAsync(string name, string trimMode, IBrowser browser, string files)
	{
		var which = $"/{name} (TrimMode {trimMode})";
		await using var context = await browser.NewContextAsync();
		context.SetDefaultTimeout(15_000);
		await context.RouteAsync("**/*", route => route.FulfillAsync(FileFor(route.Request.Url, files)));
		await context.Tracing.StartAsync(new() { Screenshots = true, Snapshots = true });
		var page = await context.NewPageAsync();
		var problems = new List<string>();
		page.PageError += (_, error) => problems.Add($"{which} threw: {error}");
		page.Console += (_, message) =>
		{
			if (message.Type is "error" or "warning")
				problems.Add($"{which} logged: {message.Text} ({message.Location})");
		};

		try
		{
			await page.GotoAsync(Address + name);
			// The render after the click, reported as needed.
			await page.RunAndWaitForConsoleMessageAsync(
				() => page.GetByRole(AriaRole.Button, new() { Name = "Count: 0" }).ClickAsync(),
				new() { Predicate = message => message.Text.Contains($"{name} render #2") && message.Text.Contains("necessary") }
			);
			await page.GetByRole(AriaRole.Button, new() { Name = "Count: 1" }).WaitForAsync();
		}
		catch (Exception exception) when (exception is TimeoutException or PlaywrightException)
		{
			problems.Add($"{which} didn't render, count a click and report it: {exception.Message}");
		}

		await context.Tracing.StopAsync(new() { Path = problems.Count > 0 ? PublishedApps.LogPath(name + TraceSuffix(trimMode)) : null });
		return problems;
	}

	/// <summary>A path without an extension is one of the app's routes. A file that isn't there is a 404, which the console names.</summary>
	private static RouteFulfillOptions FileFor(string url, string files)
	{
		var file = Path.Combine(files, Uri.UnescapeDataString(new Uri(url).AbsolutePath).TrimStart('/'));
		if (!Path.HasExtension(file))
			file = Path.Combine(files, "index.html");
		if (!File.Exists(file))
			return new() { Status = 404 };
		return new()
		{
			Path = file,
			// Playwright doesn't know this one, and Blazor warns about any other. Null leaves the rest to Playwright.
			ContentType = file.EndsWith(".wasm", StringComparison.Ordinal) ? "application/wasm" : null,
		};
	}
}
