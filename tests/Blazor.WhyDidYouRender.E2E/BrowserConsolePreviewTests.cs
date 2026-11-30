using System.Collections.Concurrent;
using Microsoft.Playwright;

namespace Blazor.WhyDidYouRender.E2E;

/// <summary>
/// v4's browser console output in a real browser, ahead of the cutover. The full console contract (every
/// scenario, exact wording) comes with the cutover; these prove the path works end to end now.
/// </summary>
public sealed class BrowserConsolePreviewTests(E2EAppFixture app) : E2ETest(app)
{
	private const string ScenarioName = "v4-counter";

	public static TheoryData<string> InteractiveModes => ["server", "wasm", "auto"];

	[Theory]
	[MemberData(nameof(InteractiveModes))]
	public async Task A_click_shows_one_collapsed_group_for_the_render_it_caused(string mode)
	{
		var frame = await OpenScenarioAsync(mode, ScenarioName);

		await frame.GetByTestId("increment").ClickAsync();
		await Assertions.Expect(frame.GetByTestId("count")).ToHaveTextAsync("1");

		var group = await WaitForConsoleAsync(ConsoleMessages, IsGroupFor("V4Counter render #2"));
		Assert.Contains("necessary", group.Text);
		Assert.Single(ConsoleMessages, IsGroupFor("V4Counter render #2"));
		Assert.Contains(ConsoleMessages, m => m.Type == "log" && m.Text.Contains("_currentCount changed"));
		await AssertNoErrorsAsync();
	}

	[Fact]
	public async Task Prerendering_puts_nothing_in_the_console_and_the_interactive_render_comes_once()
	{
		var frame = await OpenScenarioAsync("server", ScenarioName);
		await Assertions.Expect(frame).ToHaveAttributeAsync("data-interactive", "true");

		await WaitForConsoleAsync(ConsoleMessages, IsGroupFor("V4Counter render #1"));
		Assert.Single(ConsoleMessages, m => m.Type == "startGroupCollapsed" && m.Text.Contains("V4Counter"));
		await AssertNoErrorsAsync();
	}

	[Fact]
	public async Task Each_browser_sees_only_its_own_sessions_renders()
	{
		// v3 sent every user's render events to whichever browser had connected last.
		var firstFrame = await OpenScenarioAsync("server", ScenarioName);
		var firstSession = await firstFrame.GetByTestId("session-id").TextContentAsync();

		await using var secondContext = await App.Browser.NewContextAsync(new() { BaseURL = App.BaseAddress.ToString() });
		var secondPage = await secondContext.NewPageAsync();
		var secondMessages = new ConcurrentQueue<ConsoleEntry>();
		secondPage.Console += (_, message) => secondMessages.Enqueue(new(message.Type, message.Text, message.Location));
		await secondPage.GotoAsync($"/e2e/server/{ScenarioName}");
		var secondFrame = secondPage.Locator($"[data-scenario='{ScenarioName}'][data-interactive='true']");
		await Assertions.Expect(secondFrame).ToBeVisibleAsync();
		var secondSession = await secondFrame.GetByTestId("session-id").TextContentAsync();

		await firstFrame.GetByTestId("increment").ClickAsync();
		await secondFrame.GetByTestId("increment").ClickAsync();
		await secondFrame.GetByTestId("increment").ClickAsync();
		await WaitForConsoleAsync(ConsoleMessages, IsGroupFor("V4Counter render #2"));
		await WaitForConsoleAsync(secondMessages, IsGroupFor("V4Counter render #3"));

		Assert.False(string.IsNullOrEmpty(firstSession));
		Assert.NotEqual(firstSession, secondSession);
		Assert.Contains(ConsoleMessages, m => m.Text.Contains($"session {firstSession}"));
		Assert.DoesNotContain(ConsoleMessages, m => m.Text.Contains($"session {secondSession}"));
		Assert.Contains(secondMessages, m => m.Text.Contains($"session {secondSession}"));
		Assert.DoesNotContain(secondMessages, m => m.Text.Contains($"session {firstSession}"));
		Assert.DoesNotContain(ConsoleMessages, IsGroupFor("V4Counter render #3"));
		await AssertNoErrorsAsync();
	}

	private static Predicate<ConsoleEntry> IsGroupFor(string title) => m => m.Type == "startGroupCollapsed" && m.Text.Contains(title);

	private static async Task<ConsoleEntry> WaitForConsoleAsync(IEnumerable<ConsoleEntry> messages, Predicate<ConsoleEntry> match)
	{
		var deadline = DateTime.UtcNow.AddSeconds(15);
		while (true)
		{
			var found = messages.FirstOrDefault(m => match(m));
			if (found is not null)
				return found;
			if (DateTime.UtcNow > deadline)
				Assert.Fail(
					$"No matching console message after 15 seconds. Saw:\n{string.Join("\n", messages.Select(m => $"{m.Type}: {m.Text}"))}"
				);
			await Task.Delay(100, TestContext.Current.CancellationToken);
		}
	}
}
