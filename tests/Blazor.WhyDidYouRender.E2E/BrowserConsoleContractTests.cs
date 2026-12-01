using System.Collections.Concurrent;
using Microsoft.Playwright;

namespace Blazor.WhyDidYouRender.E2E;

/// <summary>
/// The browser console output, pinned: what each scenario prints, in what order, in every interactive render mode.
/// docs/output.md shows the same output to readers, so change both together.
/// </summary>
public sealed class BrowserConsoleContractTests(E2EAppFixture app) : E2ETest(app)
{
	private const string DurationSuffix = @" \(\d+(\.\d+)? ms\)$";

	public static TheoryData<string> InteractiveModes => ["server", "wasm", "auto"];

	public static TheoryData<string> PrerenderedModes => ["server", "wasm"];

	[Theory]
	[MemberData(nameof(InteractiveModes))]
	public async Task A_click_shows_one_collapsed_group_with_the_event_and_what_changed(string mode)
	{
		var frame = await OpenScenarioAsync(mode, "counter");
		var session = await frame.GetAttributeAsync("data-session-id");
		var renderer = await frame.GetAttributeAsync("data-renderer");

		await frame.GetByTestId("increment").ClickAsync();
		await Assertions.Expect(frame.GetByTestId("count")).ToHaveTextAsync("1");

		var group = await WaitForGroupAsync("Counter render #2");
		Assert.Equal(1, await CountGroupsAsync(ConsoleMessages, "Counter render #2"));
		Assert.Matches(@"^\[WhyDidYouRender\] Counter render #2 necessary" + DurationSuffix, group.Title);
		Assert.Equal(["log", "log", "table", "log"], group.Types);
		Assert.Equal("_currentCount changed", group.Body[0].Text);
		Assert.Equal("Asked for by: event: IncrementCount", group.Body[1].Text);
		Assert.Equal([("state", "_currentCount", "0", "1", "")], await group.TableRowsAsync());
		Assert.Equal($"session {session} · {renderer}", group.Body[3].Text);
		await AssertNoErrorsAsync();
	}

	[Theory]
	[MemberData(nameof(InteractiveModes))]
	public async Task A_child_rendered_again_with_the_same_values_shows_one_avoidable_group_with_a_tip(string mode)
	{
		var frame = await OpenScenarioAsync(mode, "avoidable");

		await frame.GetByTestId("rerender-parent").ClickAsync();
		await Assertions.Expect(frame.GetByTestId("parent-clicks")).ToHaveTextAsync("1");

		var parent = await WaitForGroupAsync("AvoidableParent render #2");
		Assert.StartsWith("[WhyDidYouRender] AvoidableParent render #2 necessary", parent.Title);
		Assert.Equal("_parentClicks changed", parent.Body[0].Text);

		var child = await WaitForGroupAsync("AvoidableChild render #2");
		Assert.Equal(1, await CountGroupsAsync(ConsoleMessages, "AvoidableChild render #2"));
		Assert.Matches(@"^\[WhyDidYouRender\] AvoidableChild render #2 avoidable" + DurationSuffix, child.Title);
		Assert.Equal(["log", "log", "table", "info", "log"], child.Types);
		Assert.Equal("the parent re-rendered and passed the same values", child.Body[0].Text);
		Assert.Equal("Asked for by: parameters set (1)", child.Body[1].Text);
		Assert.Equal([("parameter", "Settings", "(ChildSettings)", "(ChildSettings)", "unchanged")], await child.TableRowsAsync());
		Assert.Equal(
			"Tip: Blazor re-renders a child whenever its parent renders if any parameter is an object, EventCallback or RenderFragment. If this render is expensive, override ShouldRender.",
			child.Body[3].Text
		);
		await AssertNoErrorsAsync();
	}

	[Theory]
	[MemberData(nameof(InteractiveModes))]
	public async Task Three_StateHasChanged_calls_in_one_handler_show_as_one_render(string mode)
	{
		var frame = await OpenScenarioAsync(mode, "batched");

		await frame.GetByTestId("click").ClickAsync();
		await Assertions.Expect(frame.GetByTestId("clicks")).ToHaveTextAsync("1");
		var batched = await WaitForGroupAsync("Batched render #2");
		// The next click being render #3 shows the first click caused exactly one render.
		await frame.GetByTestId("click").ClickAsync();
		await WaitForGroupAsync("Batched render #3");

		Assert.StartsWith("[WhyDidYouRender] Batched render #2 necessary", batched.Title);
		Assert.Equal("Asked for by: event: ClickThreeTimesOver, 3 StateHasChanged → 1 render", batched.Body[1].Text);
		Assert.Equal(1, await CountGroupsAsync(ConsoleMessages, "Batched render #2"));
		await AssertNoErrorsAsync();
	}

	[Theory]
	[MemberData(nameof(InteractiveModes))]
	public async Task A_timer_ticks_for_ten_seconds_and_no_tick_is_called_avoidable(string mode)
	{
		// Issue #10: in Interactive Server, every timer-driven render logged a session error.
		var frame = await OpenScenarioAsync(mode, "timer");

		await Assertions.Expect(frame.GetByTestId("ticks")).ToHaveTextAsync("10", new() { Timeout = 20_000 });
		var tenthTick = await WaitForGroupAsync("Ticker render #11");

		var ticks = (await ShowAsync(ConsoleMessages))
			.Where(m => m.Type == "startGroupCollapsed" && m.Text.StartsWith("[WhyDidYouRender] Ticker render #", StringComparison.Ordinal))
			.Skip(1)
			.ToList();
		Assert.True(ticks.Count >= 10, $"Expected a group for each of the 10 ticks, saw {ticks.Count}.");
		Assert.All(ticks, tick => Assert.Matches(@"^\[WhyDidYouRender\] Ticker render #\d+ necessary", tick.Text));
		Assert.Equal("Asked for by: StateHasChanged (via InvokeAsync)", tenthTick.Body[1].Text);
		await AssertNoErrorsAsync();
	}

	[Fact]
	public async Task A_static_render_is_logged_on_the_server_and_puts_nothing_in_the_console()
	{
		await OpenScenarioAsync("static", "counter");
		await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

		if (App.CanReadServerLogs)
			Assert.Contains(
				App.ServerLogs.GetSnapshot(),
				r =>
					r.Category == WhyDidYouRenderRenderCategory
					&& r.Message.StartsWith("Counter render #1: first render", StringComparison.Ordinal)
			);
		Assert.DoesNotContain(await ShowAsync(ConsoleMessages), m => m.Text.Contains("[WhyDidYouRender]"));
		await AssertNoErrorsAsync();
	}

	[Theory]
	[MemberData(nameof(PrerenderedModes))]
	public async Task The_prerender_stays_in_the_server_log_and_the_interactive_render_comes_once(string mode)
	{
		var frame = await OpenScenarioAsync(mode, "counter");
		var session = await frame.GetAttributeAsync("data-session-id");

		var firstRender = await WaitForGroupAsync("Counter render #1");

		Assert.Equal(1, await CountGroupsAsync(ConsoleMessages, "Counter render #1"));
		Assert.StartsWith("[WhyDidYouRender] Counter render #1 first render", firstRender.Title);
		Assert.Equal("the baseline later renders are compared with", firstRender.Body[0].Text);
		Assert.Equal($"session {session}", firstRender.Body[^1].Text.Split(" · ")[0]);
		if (App.CanReadServerLogs)
		{
			var prerender = Assert.Single(
				App.ServerLogs.GetSnapshot(),
				r =>
					r.Category == WhyDidYouRenderRenderCategory
					&& r.Message.StartsWith("Counter render #1: first render", StringComparison.Ordinal)
					&& !r.Message.Contains($"[session {session}]")
			);
			Assert.Matches(@"\[session [0-9a-f]{8}\]$", prerender.Message);
		}
		await AssertNoErrorsAsync();
	}

	[Fact]
	public async Task Each_browser_sees_only_its_own_sessions_renders()
	{
		// 3.x sent every user's render events to whichever browser had connected last.
		var firstFrame = await OpenScenarioAsync("server", "counter");
		var firstSession = await firstFrame.GetAttributeAsync("data-session-id");

		await using var secondContext = await App.Browser.NewContextAsync(new() { BaseURL = App.BaseAddress.ToString() });
		var secondPage = await secondContext.NewPageAsync();
		var secondMessages = new ConcurrentQueue<ConsoleEntry>();
		secondPage.Console += (_, message) => secondMessages.Enqueue(ConsoleEntry.From(message));
		await secondPage.GotoAsync("/e2e/server/counter");
		var secondFrame = secondPage.Locator("[data-scenario='counter'][data-interactive='true']");
		await Assertions.Expect(secondFrame).ToBeVisibleAsync();
		var secondSession = await secondFrame.GetAttributeAsync("data-session-id");

		await firstFrame.GetByTestId("increment").ClickAsync();
		await secondFrame.GetByTestId("increment").ClickAsync();
		await secondFrame.GetByTestId("increment").ClickAsync();
		await WaitForGroupAsync("Counter render #2");
		await WaitForGroupAsync(secondMessages, "Counter render #3");

		Assert.Matches("^[0-9a-f]{8}$", firstSession);
		Assert.NotEqual(firstSession, secondSession);
		var firstConsole = await ShowAsync(ConsoleMessages);
		var secondConsole = await ShowAsync(secondMessages);
		Assert.Contains(firstConsole, m => m.Text.Contains($"session {firstSession}"));
		Assert.DoesNotContain(firstConsole, m => m.Text.Contains($"session {secondSession}"));
		Assert.Contains(secondConsole, m => m.Text.Contains($"session {secondSession}"));
		Assert.DoesNotContain(secondConsole, m => m.Text.Contains($"session {firstSession}"));
		Assert.Equal(0, await CountGroupsAsync(ConsoleMessages, "Counter render #3"));
		await AssertNoErrorsAsync();
	}

	[Fact]
	public async Task Pausing_and_resuming_the_circuit_starts_a_new_session_without_errors()
	{
		var frame = await OpenScenarioAsync("server", "counter");
		var pausedSession = await frame.GetAttributeAsync("data-session-id");

		Assert.True(await Page.EvaluateAsync<bool>("() => Blazor.pauseCircuit()"));
		Assert.True(await Page.EvaluateAsync<bool>("() => Blazor.resumeCircuit()"));
		await Assertions.Expect(frame).Not.ToHaveAttributeAsync("data-session-id", pausedSession!);
		var resumedSession = await frame.GetAttributeAsync("data-session-id");
		await frame.GetByTestId("increment").ClickAsync();

		var click = await WaitForGroupAsync("Counter render #2");
		Assert.Equal($"session {resumedSession} · Server", click.Body[^1].Text);
		await AssertNoErrorsAsync();
	}
}
