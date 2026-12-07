using System.Text.RegularExpressions;
using Blazor.WhyDidYouRender.Configuration;
using Blazor.WhyDidYouRender.Samples.Shared;
using Blazor.WhyDidYouRender.Samples.Shared.Pages;
using Blazor.WhyDidYouRender.Tracking;
using Microsoft.AspNetCore.Components;

namespace Blazor.WhyDidYouRender.Tests.Samples;

/// <summary>
/// Keeps what the sample pages say about the reports in step with the reports. Each page's claims come from the page
/// itself, in reading order: everything in <c>em</c>, and each value change in <c>code</c>. The steps below do what the
/// page tells its reader to do, and return the report each claim is about, in that same order.
/// </summary>
public class SamplePageTextTests
{
	private static readonly Dictionary<Type, Func<OpenSamplePage, Task<SampleReport[]>>> Steps = new()
	{
		[typeof(AfterRender)] = async page =>
		{
			var first = await page.ClickAsync("Render again");
			var second = await page.ClickAsync("Render again");
			return [first, first, second];
		},
		[typeof(BackgroundThread)] = async page =>
		{
			await page.ClickAsync("StateHasChanged from Task.Run");
			var warning = await page.NextAsync();
			Assert.Contains(RenderEventFormatter.OffRendererThreadProblem, warning.LogLine);
			await page.NextAsync();
			var click = await page.ClickAsync("InvokeAsync(StateHasChanged) from Task.Run");
			var update = await page.NextAsync();
			Assert.Equal(click.Quotes[0], update.Quotes[0]); // "two necessary renders"
			return [click, update];
		},
		[typeof(BatchedCalls)] = async page => [.. Enumerable.Repeat(await page.ClickAsync("Add a ticket"), 3)],
		[typeof(Counter)] = async page =>
		{
			var increment = await page.ClickAsync("Increment");
			return [increment, increment, await page.ClickAsync("StateHasChanged, changing nothing")];
		},
		[typeof(FrequentRenders)] = async page =>
		{
			Assert.Contains($"more than {new WhyDidYouRenderConfig().FrequentRerenderThreshold} renders in a second", page.Text);
			await page.ClickAsync("Start");
			var tick = await page.FireTimerAsync();
			// A necessary render is only a warning when it's frequent. The limit is for when it never is.
			for (var ticks = 1; !tick.IsWarning && ticks < 100; ticks++)
				tick = await page.FireTimerAsync();
			return [tick, tick, tick];
		},
		[typeof(HostedTracker)] = async page =>
		{
			var first = await page.ClickAsync("Next page");
			var second = await page.ClickAsync("Next page");
			var refresh = await page.ClickAsync("Refresh");
			return [first, first, second, refresh, refresh];
		},
		[typeof(Home)] = async page =>
		{
			var first = page.Open(typeof(Home));
			page.Open(typeof(Counter));
			var increment = await page.ClickAsync("Increment");
			var refresh = await page.ClickAsync("StateHasChanged, changing nothing");
			page.Open(typeof(StateTracking));
			return [first, first, increment, refresh, await page.ClickAsync("Add an item")];
		},
		[typeof(InjectedService)] = async page =>
		{
			var first = await page.ClickAsync("Mark as read");
			var second = await page.ClickAsync("Mark as read");
			await page.ClickAsync("Mark as read", index: 1);
			var secondOnClearCard = await page.ClickAsync("Mark as read", index: 1);
			return [first, second, second, secondOnClearCard, second];
		},
		[typeof(Intentional)] = async page =>
		{
			await page.ClickAsync("Change the value");
			var second = await page.NextAsync();
			await page.NextAsync();
			await page.TickBoxAsync();
			await page.ClickAsync("Change the value");
			var intentional = await page.NextAsync();
			return [second, intentional, await page.NextAsync()];
		},
		[typeof(ParentRerenders)] = async page =>
		{
			await page.ClickAsync("Re-render the parent");
			return [await page.NextAsync(), await page.NextAsync()];
		},
		[typeof(SetOnce)] = async page =>
		{
			await page.FireTimerAsync();
			return [.. Enumerable.Repeat(await page.NextAsync(), 3)];
		},
		[typeof(StateTracking)] = async page =>
		{
			var addToPlain = await page.ClickAsync("Add an item");
			var addToMarked = await page.ClickAsync("Add an item", index: 1);
			var replace = await page.ClickAsync("Replace it with a new one");
			var refresh = await page.ClickAsync("StateHasChanged");
			// "On a component whose fields the tracker can all see": the counter is one.
			page.Open(typeof(Counter));
			return [addToPlain, addToMarked, addToMarked, replace, refresh, await page.ClickAsync("StateHasChanged, changing nothing")];
		},
		[typeof(TimerPage)] = async page => [.. Enumerable.Repeat(await page.FireTimerAsync(), 3)],
		[typeof(TwoWayBinding)] = async page =>
		{
			var parent = await page.TypeAsync("Adam");
			var box = await page.NextAsync();
			return [parent, parent, box, box, box, box];
		},
	};

	/// <summary>Claims bUnit can't show, by page, with why.</summary>
	private static readonly Dictionary<Type, (string Claim, string Why)> NotShownHere = new()
	{
		[typeof(BackgroundThread)] = ("avoidable", "Only in WebAssembly, with its one thread. Here StateHasChanged throws."),
	};

	public static TheoryData<Type> Pages =>
		[.. typeof(SampleRoutes).Assembly.GetTypes().Where(type => type.IsDefined(typeof(RouteAttribute), inherit: false))];

	[Theory]
	[MemberData(nameof(Pages))]
	public async Task A_page_says_what_the_reports_say(Type pageType)
	{
		await using var page = new OpenSamplePage(pageType);
		var hasSteps = Steps.TryGetValue(pageType, out var steps);
		Assert.True(
			hasSteps == page.HasExplanation,
			$"{pageType.Name} needs steps here if it has an .explain block, and none if it doesn't."
		);
		if (steps is null)
			return;

		var claims = page.Claims.ToList();
		if (NotShownHere.TryGetValue(pageType, out var notShown))
			Assert.True(claims.Remove(notShown.Claim), $"{pageType.Name} no longer says \"{notShown.Claim}\".");

		var reports = await steps(page);
		Assert.Empty(page.TakeUnread());
		Assert.True(
			claims.Count == reports.Length,
			$"{pageType.Name} makes {claims.Count} claims, but its steps return {reports.Length} reports: {string.Join(" | ", claims)}"
		);
		Assert.All(
			claims.Zip(reports),
			pair =>
				Assert.True(
					pair.Second.Quotes.Any(quote => WithoutRenderCount(quote) == WithoutRenderCount(pair.First)),
					$"{pageType.Name} says \"{pair.First}\" about this report: {pair.Second.LogLine}"
				)
		);
	}

	/// <summary>How many renders a frequent one counts depends on how fast they came.</summary>
	private static string WithoutRenderCount(string text) => Regex.Replace(text, @"^frequent: \d+", "frequent: N");
}
