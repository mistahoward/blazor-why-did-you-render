using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace Blazor.WhyDidYouRender.MauiTests;

/// <summary>The shared sample pages, in the MAUI sample's own window on Windows.</summary>
public sealed class SamplePagesTests : MauiSampleTest
{
	/// <summary>Every link in the menu, and the page component whose first render it should report.</summary>
	private static readonly (string Link, string Component)[] Pages =
	[
		("Start here", "Home"),
		("Counter", "Counter"),
		("A parent re-renders its children", "ParentRerenders"),
		("A parameter set once (#13)", "SetOnce"),
		("What the tracker can see", "StateTracking"),
		("State changed after a render (#8)", "AfterRender"),
		("A timer (#10)", "TimerPage"),
		("Intentional renders (#2)", "Intentional"),
		("StateHasChanged from another thread (#6)", "BackgroundThread"),
		("Several StateHasChanged calls, one render", "BatchedCalls"),
		("Frequent renders", "FrequentRenders"),
		("Two-way binding", "TwoWayBinding"),
		("An injected service", "InjectedService"),
		("A component with its own base class", "HostedTracker"),
	];

	[Fact]
	public async Task Every_page_in_the_menu_renders_and_reports_its_first_render()
	{
		Assert.Equal(Pages.Select(p => p.Link), await MenuLinks.AllInnerTextsAsync());
		foreach (var (link, component) in Pages)
		{
			await OpenPageAsync(link);
			await Assertions.Expect(Page.Locator("h1")).ToHaveTextAsync(link == "Start here" ? "WhyDidYouRender samples" : link);
			await WaitForGroupAsync($"{component} render #1 first render");
			await AssertNoErrorsAsync();
		}
		await Assertions.Expect(Page.Locator(".sample-footer")).ToContainTextAsync("Rendered by WebView, interactive.");
	}

	[Fact]
	public async Task The_counter_reports_a_necessary_render_and_an_avoidable_one()
	{
		await OpenPageAsync("Counter");

		await Page.GetByRole(AriaRole.Button, new() { Name = "Increment" }).ClickAsync();
		await Assertions.Expect(Page.GetByText("Count: 1")).ToBeVisibleAsync();
		var necessary = await WaitForGroupAsync("Counter render #2 necessary");
		Assert.Equal("_count changed", necessary.Body[0].Text);
		Assert.Equal([("state", "_count", "0", "1", "")], await necessary.TableRowsAsync());

		await Page.GetByRole(AriaRole.Button, new() { Name = "StateHasChanged, changing nothing" }).ClickAsync();
		var avoidable = await WaitForGroupAsync("Counter render #3 avoidable");
		Assert.Equal("nothing it tracks changed since the last render", avoidable.Body[0].Text);
		await AssertNoErrorsAsync();
	}

	[Fact]
	public async Task StateHasChanged_from_another_thread_gives_the_warning_the_page_promises()
	{
		await OpenPageAsync("StateHasChanged from another thread (#6)");

		await Page.GetByRole(AriaRole.Button, new() { Name = "StateHasChanged from Task.Run", Exact = true }).ClickAsync();
		await Assertions.Expect(Page.GetByText("Outcome: threw InvalidOperationException")).ToBeVisibleAsync();
		// The warning comes before this render, so it's there by now.
		await WaitForGroupAsync("BackgroundThread render #3 necessary");
		var warning = Assert.Single(await ShownConsoleAsync(), m => m.Type == "warning" && m.Text.StartsWith("[WhyDidYouRender]"));
		Assert.StartsWith("[WhyDidYouRender] BackgroundThread called StateHasChanged from a background thread\n", warning.Text);
		await AssertNoErrorsAsync();
	}

	/// <summary>It's for the Blazor Web App sample. Here it loads the same pages again, still in the app's window and still not WebAssembly.</summary>
	[Fact]
	public async Task The_link_to_WebAssembly_reloads_the_app_and_it_keeps_working()
	{
		var session = Page.Locator(".sample-footer code");
		var firstSession = await session.InnerTextAsync();
		await Page.GetByRole(AriaRole.Link, new() { Name = "like this" }).ClickAsync();

		await Assertions.Expect(Page).ToHaveURLAsync(new Regex(@"\?mode=wasm$"));
		// Only a reload starts another session.
		await Assertions.Expect(session).ToHaveTextAsync(new Regex($"^(?!{firstSession})[0-9a-f]{{8}}$"));
		await Assertions.Expect(Page.Locator(".sample-footer")).ToContainTextAsync("Rendered by WebView, interactive.");
		await OpenPageAsync("Counter");
		await Page.GetByRole(AriaRole.Button, new() { Name = "Increment" }).ClickAsync();
		await WaitForGroupAsync("Counter render #2 necessary");
		await AssertNoErrorsAsync();
	}
}
