using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace Blazor.WhyDidYouRender.E2E;

/// <summary>
/// The browser console output, pinned: what each scenario prints, in what order, in every interactive render mode.
/// docs/output.md shows the same output to readers, so change both together.
/// </summary>
public sealed class BrowserConsoleContractTests(E2EAppFixture app) : E2ETest(app)
{
	private const string DurationSuffix = @" \(\d+(\.\d+)? ms\)$";

	// What .NET really sends, word for word; BrowserConsoleSinkTests pins the same text there.
	private const string FailureNote = "A render or warning couldn't be shown in full:";
	private const string DroppedNote = "12 message(s) weren't shown: the browser couldn't be reached, or too many arrived at once.";

	private const string OneChange = """[{ "kind": "state", "name": "_a", "previous": "0", "current": "1", "note": null }]""";

	public static TheoryData<string> ServerAndWebAssemblyModes => ["server", "wasm"];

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
		Assert.Equal(["warning", "log", "table", "info", "log"], child.Types);
		Assert.Equal("the parent re-rendered and passed the same values", child.Body[0].Text);
		Assert.Equal("Asked for by: parameters set (1)", child.Body[1].Text);
		Assert.Equal([("parameter", "Settings", "(ChildSettings)", "(ChildSettings)", "unchanged")], await child.TableRowsAsync());
		Assert.Equal(
			"Tip: When a parent renders, Blazor re-renders a child unless it can tell that no parameter changed, and it only can for strings, numbers and a few other types. If this render is expensive, override ShouldRender.",
			child.Body[3].Text
		);
		await AssertNoErrorsAsync();
	}

	[Theory]
	[MemberData(nameof(ServerAndWebAssemblyModes))]
	public async Task A_frequent_render_says_how_frequent_and_is_a_warning_even_when_it_is_necessary(string mode)
	{
		var frame = await OpenScenarioAsync(mode, "frequent");

		await frame.GetByTestId("count-to-seven").ClickAsync();
		await Assertions.Expect(frame.GetByTestId("count")).ToHaveTextAsync("7");
		var first = await WaitForGroupAsync("FrequentRenders render #2");
		var seventh = await WaitForGroupAsync("FrequentRenders render #8");

		Assert.Equal("log", first.Types.First());
		Assert.Matches(
			@"^\[WhyDidYouRender\] FrequentRenders render #8 necessary \(\d+(\.\d+)? ms, frequent: [78] renders in the last second\)$",
			seventh.Title
		);
		Assert.Equal(("warning", "_count changed"), (seventh.Body[0].Type, seventh.Body[0].Text));
		await AssertNoErrorsAsync();
	}

	[Theory]
	[MemberData(nameof(ServerAndWebAssemblyModes))]
	public async Task A_render_it_cannot_judge_has_its_own_color_and_says_what_it_cannot_see(string mode)
	{
		var frame = await OpenScenarioAsync(mode, "cart-badge");
		var session = await frame.GetAttributeAsync("data-session-id");
		var renderer = await frame.GetAttributeAsync("data-renderer");

		await frame.GetByTestId("add").ClickAsync();
		var group = await WaitForGroupAsync("CartBadge render #2");

		Assert.Matches(@"^\[WhyDidYouRender\] CartBadge render #2 can't tell" + DurationSuffix, group.Title);
		Assert.Contains("color: #2563eb; font-weight: bold", (await group.Start.Entry.ArgumentsAsync()).Select(a => a.GetString()));
		Assert.Equal(
			[
				("log", "it can't see inside Cart"),
				("log", "Asked for by: event: AddToCart"),
				(
					"info",
					"Tip: If a service doesn't change what this component shows, mark it [IgnoreState], on its [Inject] property (an @inject line can't take it) or its primary constructor parameter."
				),
				("log", $"session {session} · {renderer}"),
			],
			group.Body.Select(m => (m.Type, m.Text))
		);
		await AssertNoErrorsAsync();
	}

	[Theory]
	[MemberData(nameof(ServerAndWebAssemblyModes))]
	public async Task Changes_past_the_limit_are_counted_under_the_table(string mode)
	{
		var frame = await OpenScenarioAsync(mode, "many-changes");

		await frame.GetByTestId("change-all").ClickAsync();
		var group = await WaitForGroupAsync("ManyChanges render #2");

		Assert.Equal(10, (await group.TableRowsAsync()).Count);
		Assert.Equal(["log", "log", "table", "log", "log"], group.Types);
		Assert.Equal("…and 2 more", group.Body[3].Text);
		await AssertNoErrorsAsync();
	}

	[Theory]
	[MemberData(nameof(ServerAndWebAssemblyModes))]
	public async Task A_parameter_the_component_set_itself_is_marked_in_the_table(string mode)
	{
		await OpenScenarioAsync(mode, "text-box");

		await Page.GetByTestId("text").FillAsync("ab");
		var group = await WaitForGroupAsync("TextBox render #2");

		Assert.Matches(@"^\[WhyDidYouRender\] TextBox render #2 necessary" + DurationSuffix, group.Title);
		Assert.Equal("Value changed", group.Body[0].Text);
		Assert.Equal("Asked for by: parameters set (2), event: OnInput", group.Body[1].Text);
		Assert.Equal(
			[
				("parameter", "Value", "\"a\"", "\"ab\"", "set by the component"),
				("parameter", "ValueChanged", "(EventCallback<String>)", "(EventCallback<String>)", "unchanged"),
			],
			await group.TableRowsAsync()
		);
		await AssertNoErrorsAsync();
	}

	[Fact]
	public async Task At_Minimal_verbosity_each_render_is_one_line_and_an_avoidable_one_is_a_warning()
	{
		var frame = await OpenScenarioAsync("wasm", "avoidable", "?verbosity=Minimal");

		await frame.GetByTestId("rerender-parent").ClickAsync();
		await WaitUntilAsync(() => ConsoleMessages.Any(m => m.Text.Contains("AvoidableChild render #2")), "the child's render");

		var shown = (await ShowAsync(ConsoleMessages)).Where(m => m.Text.StartsWith(ConsolePrefix, StringComparison.Ordinal)).ToList();
		Assert.Equal(["log", "log", "log", "warning"], shown.Select(m => m.Type));
		Assert.Matches(@"^\[WhyDidYouRender\] AvoidableParent render #2 necessary" + DurationSuffix, shown[2].Text);
		Assert.Matches(@"^\[WhyDidYouRender\] AvoidableChild render #2 avoidable" + DurationSuffix, shown[3].Text);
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
		await frame.GetByTestId("click").ClickAsync();
		await Assertions.Expect(frame.GetByTestId("clicks")).ToHaveTextAsync("2");
		var next = await WaitForGroupAsync("Batched render #3");

		Assert.StartsWith("[WhyDidYouRender] Batched render #2 necessary", batched.Title);
		Assert.Equal("Asked for by: event: ClickThreeTimesOver, 3 StateHasChanged → 1 render", batched.Body[1].Text);
		Assert.Equal([("state", "_clicks", "0", "1", "")], await batched.TableRowsAsync());
		Assert.Equal(1, await CountGroupsAsync(ConsoleMessages, "Batched render #2"));
		// Render #3 being the second click's (_clicks 1 → 2) shows the first click caused exactly one render.
		Assert.Equal([("state", "_clicks", "1", "2", "")], await next.TableRowsAsync());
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

	[Theory]
	[MemberData(nameof(InteractiveModes))]
	public async Task A_render_asked_for_on_purpose_is_necessary_where_a_plain_refresh_is_avoidable(string mode)
	{
		var frame = await OpenScenarioAsync(mode, "intentional");

		await frame.GetByTestId("refresh").ClickAsync();
		await Assertions.Expect(frame.GetByTestId("clicks")).ToHaveTextAsync("1");
		var plain = await WaitForGroupAsync("IntentionalRefresh render #2");
		await frame.GetByTestId("refresh-intentionally").ClickAsync();
		await Assertions.Expect(frame.GetByTestId("clicks")).ToHaveTextAsync("2");
		var intentional = await WaitForGroupAsync("IntentionalRefresh render #3");

		Assert.Matches(@"^\[WhyDidYouRender\] IntentionalRefresh render #2 avoidable" + DurationSuffix, plain.Title);
		Assert.Equal("Asked for by: event: Refresh, StateHasChanged", plain.Body[1].Text);
		Assert.Matches(@"^\[WhyDidYouRender\] IntentionalRefresh render #3 necessary" + DurationSuffix, intentional.Title);
		Assert.Equal(["log", "log", "log"], intentional.Types);
		Assert.Equal("asked for with StateHasChangedIntentionally, so it isn't judged", intentional.Body[0].Text);
		Assert.Equal("Asked for by: event: RefreshIntentionally, StateHasChanged, marked intentional", intentional.Body[1].Text);
		await AssertNoErrorsAsync();
	}

	[Fact]
	public async Task StateHasChanged_from_a_background_thread_on_Server_gives_one_warning_saying_what_to_do()
	{
		var frame = await OpenScenarioAsync("server", "background-thread");
		var session = await frame.GetAttributeAsync("data-session-id");

		await frame.GetByTestId("update-from-background").ClickAsync();
		await Assertions.Expect(frame.GetByTestId("outcome")).ToHaveTextAsync("threw InvalidOperationException");
		// A second time: still one warning, because it's once per component.
		await frame.GetByTestId("update-from-background").ClickAsync();
		await WaitForGroupAsync("BackgroundUpdate render #5");

		var warning = Assert.Single(await ShowAsync(ConsoleMessages), IsLibraryConsoleWarning);
		Assert.Equal(
			"[WhyDidYouRender] BackgroundUpdate called StateHasChanged from a background thread\n"
				+ "Blazor only renders a component from its renderer's thread. Use await InvokeAsync(StateHasChanged) instead: "
				+ "called directly from another thread, StateHasChanged throws, or does nothing at all when a render is already queued.\n"
				+ $"session {session} · Server",
			warning.Text
		);
		if (App.CanReadServerLogs)
			Assert.Single(
				App.ServerLogs.GetSnapshot(),
				r =>
					r.Id.Id == 2100
					&& r.Message.StartsWith("BackgroundUpdate called StateHasChanged from a background thread", StringComparison.Ordinal)
			);
		await AssertNoErrorsAsync();
	}

	[Fact]
	public async Task Renders_and_warnings_sent_together_show_in_the_order_they_happened()
	{
		await OpenScenarioAsync("static", "counter");

		await LogBatchAsync(
			$$"""
			{
				"entries": [
					{ "render": {{RenderJson("First")}}, "warning": null },
					{ "render": null, "warning": { "title": "Warning", "advice": "advice", "footer": "session" } },
					{ "render": {{RenderJson("Last")}}, "warning": null }
				],
				"droppedNote": null,
				"failureNote": "{{FailureNote}}"
			}
			"""
		);
		await WaitForGroupAsync("Last");

		var titles = (await ShowAsync(ConsoleMessages))
			.Where(m => m.Type == "startGroupCollapsed" || IsLibraryConsoleWarning(m))
			.Select(m => m.Text.Split(' ', '\n')[1]);
		Assert.Equal(["First", "Warning", "Last"], titles);
		await AssertNoErrorsAsync();
	}

	[Theory]
	[MemberData(nameof(ServerAndWebAssemblyModes))]
	public async Task A_script_cached_before_an_upgrade_is_not_used(string mode)
	{
		// What a browser or a proxy would still serve for the address without a version.
		await Page.RouteAsync(
			new Regex(@"whydidyourender[^?]*\.js$"),
			route => route.FulfillAsync(new() { ContentType = "text/javascript", Body = "export function anOlderName() {}" })
		);
		var frame = await OpenScenarioAsync(mode, "counter");

		await frame.GetByTestId("increment").ClickAsync();

		await WaitForGroupAsync("Counter render #2");
		await AssertNoErrorsAsync();
	}

	[Theory]
	[InlineData("throw new TypeError('no table')", "TypeError: no table")]
	[InlineData("throw Object.create(null)", "[object]")]
	[InlineData("throw { toString() { throw new Error('no text'); } }", "[object]")]
	public async Task An_entry_that_cannot_be_drawn_says_so_and_the_rest_still_show(string whatTheTableDoes, string shownError)
	{
		await OpenScenarioAsync("static", "counter");
		await Page.EvaluateAsync($"() => {{ console.table = () => {{ {whatTheTableDoes}; }}; }}");

		await LogBatchAsync(
			$$"""
			{
				"entries": [
					{ "render": {{RenderJson("First")}}, "warning": null },
					{ "render": {{RenderJson("Broken", OneChange)}}, "warning": null },
					{ "render": {{RenderJson("Last")}}, "warning": null }
				],
				"droppedNote": "{{DroppedNote}}",
				"failureNote": "{{FailureNote}}"
			}
			"""
		);
		await WaitUntilAsync(() => ConsoleMessages.Any(m => m.Text.Contains(DroppedNote)), "the dropped note");

		var shown = await ShowAsync(ConsoleMessages);
		Assert.Equal(
			[
				.. (string[])["startGroupCollapsed", "log", "log", "endGroup"],
				.. (string[])["startGroupCollapsed", "log", "endGroup", "warning"],
				.. (string[])["startGroupCollapsed", "log", "log", "endGroup", "warning"],
			],
			shown.Select(m => m.Type)
		);
		Assert.Equal($"[WhyDidYouRender] {FailureNote} {shownError}", shown[7].Text);
		Assert.Equal($"[WhyDidYouRender] {DroppedNote}", shown[12].Text);
		await AssertNoErrorsAsync();
	}

	[Fact]
	public async Task With_no_changes_listed_their_count_is_drawn_without_a_table()
	{
		const string count = "2 parameters or fields not listed";
		await OpenScenarioAsync("static", "counter");

		await LogBatchAsync(
			$$"""
			{
				"entries": [{ "render": {{RenderJson("Only", moreChanges: $"\"{count}\"")}}, "warning": null }],
				"droppedNote": null,
				"failureNote": "{{FailureNote}}"
			}
			"""
		);
		var group = await WaitForGroupAsync("Only");

		Assert.Equal([("log", "why"), ("log", count), ("log", "session")], group.Body.Select(m => (m.Type, m.Text)));
		await AssertNoErrorsAsync();
	}

	/// <summary>
	/// Calls the script the way .NET does, for what no component can cause on cue. BrowserScriptContractTests checks that
	/// .NET sends this shape, and BrowserConsoleSinkTests what it sends.
	/// </summary>
	private Task LogBatchAsync(string json) =>
		Page.EvaluateAsync("async json => (await import('/_content/Blazor.WhyDidYouRender/whydidyourender.js')).logBatch(json)", json);

	private static string RenderJson(string title, string changes = "[]", string moreChanges = "null") =>
		$$"""
			{
				"title": "{{title}}", "verdict": "Necessary", "verdictText": "necessary", "severity": "Info", "timing": null,
				"details": {
					"headline": "why", "triggers": null, "changes": {{changes}}, "moreChanges": {{moreChanges}}, "tip": null, "footer": "session"
				}
			}
			""";

	[Fact]
	public async Task In_WebAssembly_there_is_one_thread_so_the_call_works_and_nothing_is_reported()
	{
		var frame = await OpenScenarioAsync("wasm", "background-thread");

		await frame.GetByTestId("update-from-background").ClickAsync();
		await Assertions.Expect(frame.GetByTestId("outcome")).ToHaveTextAsync("no exception");
		var afterTheWork = await WaitForGroupAsync("BackgroundUpdate render #4");

		Assert.Equal("_outcome changed", afterTheWork.Body[0].Text);
		Assert.DoesNotContain(await ShowAsync(ConsoleMessages), IsLibraryConsoleWarning);
		await AssertNoErrorsAsync();
	}

	[Theory]
	[MemberData(nameof(ServerAndWebAssemblyModes))]
	public async Task InvokeAsync_from_a_background_thread_is_fine_and_the_render_says_it_came_through_InvokeAsync(string mode)
	{
		var frame = await OpenScenarioAsync(mode, "background-thread");

		await frame.GetByTestId("update-through-invokeasync").ClickAsync();
		await Assertions.Expect(frame.GetByTestId("outcome")).ToHaveTextAsync("updated through InvokeAsync");
		var update = await WaitForGroupAsync("BackgroundUpdate render #3");

		Assert.Equal("_outcome changed", update.Body[0].Text);
		Assert.Equal("Asked for by: StateHasChanged (via InvokeAsync)", update.Body[1].Text);
		Assert.DoesNotContain(await ShowAsync(ConsoleMessages), IsLibraryConsoleWarning);
		await AssertNoErrorsAsync();
	}

	[Fact]
	public async Task In_WebAssembly_renders_go_to_the_logger_once_the_script_has_failed_to_load()
	{
		const string script = "_content/Blazor.WhyDidYouRender/whydidyourender";
		await Page.RouteAsync(url => url.Contains(script), route => route.FulfillAsync(new() { Status = 404 }));
		var frame = await OpenScenarioAsync("wasm", "counter");
		await WaitUntilAsync(() => ConsoleMessages.Any(IsScriptWarning), "the warning that the script couldn't load");

		await frame.GetByTestId("increment").ClickAsync();
		await Assertions.Expect(frame.GetByTestId("count")).ToHaveTextAsync("1");

		await WaitUntilAsync(() => ConsoleMessages.Any(IsSecondRender), "the render in WebAssembly's console log");
		var render = Assert.Single(ConsoleMessages, IsSecondRender);
		Assert.StartsWith($"info: {WhyDidYouRenderRenderCategory}[2000]", render.Text);
		Assert.Equal(0, await CountGroupsAsync(ConsoleMessages, "Counter render #2"));
		await AssertNoErrorsAsync(isExpected: m => IsScriptWarning(m) || m.Location.Contains(script));

		static bool IsScriptWarning(ConsoleEntry message) =>
			message.Text.StartsWith($"warn: {WhyDidYouRenderLogCategoryPrefix}[1102]", StringComparison.Ordinal);
		static bool IsSecondRender(ConsoleEntry message) => message.Text.Contains("Counter render #2: necessary");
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
		Assert.DoesNotContain(await ShowAsync(ConsoleMessages), m => m.Text.Contains(ConsolePrefix));
		await AssertNoErrorsAsync();
	}

	[Theory]
	[MemberData(nameof(ServerAndWebAssemblyModes))]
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
		// Blazor sends the result of a JavaScript call without handling a failure, so a call still running when the circuit
		// pauses is an uncaught page error, whoever made it. Once the group is drawn, the library's calls are done.
		// https://github.com/dotnet/aspnetcore/blob/v10.0.15/src/Components/Web.JS/src/Platform/Circuits/CircuitManager.ts#L428-L431
		await WaitForGroupAsync("Counter render #1");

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
