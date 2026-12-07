using Microsoft.Playwright;

namespace Blazor.WhyDidYouRender.E2E;

/// <summary>
/// Behavior checks in every render mode: tracked components behave like ordinary ones, because
/// TrackedComponentBase takes over event handling and rendering. BrowserConsoleContractTests checks what the
/// library prints.
/// </summary>
public sealed class RenderModeTests(E2EAppFixture app) : E2ETest(app)
{
	[Fact]
	public async Task Static_counter_renders_on_the_server_without_interactivity()
	{
		var frame = await OpenScenarioAsync("static", "counter");

		await Assertions.Expect(frame).ToHaveAttributeAsync("data-renderer", "Static");
		await Assertions.Expect(frame.GetByTestId("count")).ToHaveTextAsync("0");
		await AssertNoErrorsAsync();
	}

	[Fact]
	public async Task Static_page_with_its_own_route_renders()
	{
		var frame = await OpenScenarioAsync("static", "routed-page");

		await Assertions.Expect(frame.GetByTestId("count")).ToHaveTextAsync("0");
		await AssertNoErrorsAsync();
	}

	/// <summary>
	/// Blazor creates these pages by reflection, from a route or a name, so the trimmer sees nobody create them. It only
	/// proves something about trimming where the library is trimmed and no other component names a tracked one.
	/// </summary>
	[Theory]
	[InlineData("server", "ServerPage")]
	[InlineData("wasm", "WasmPage")]
	[InlineData("auto", "AutoPage")]
	[InlineData("auto-cached", "AutoPage")]
	public async Task A_page_with_its_own_route_handles_a_click_and_reports_the_render(string mode, string page)
	{
		var frame = await OpenScenarioAsync(mode, "routed-page");

		await frame.GetByTestId("increment").ClickAsync();
		await Assertions.Expect(frame.GetByTestId("count")).ToHaveTextAsync("1");

		var group = await WaitForGroupAsync($"{page} render #2");
		Assert.Equal(["_count changed", "Asked for by: event: Increment"], group.Body.Take(2).Select(m => m.Text));
		await AssertNoErrorsAsync();
	}

	[Theory]
	[MemberData(nameof(InteractiveModes))]
	public async Task Counter_increments_on_click(string mode)
	{
		var frame = await OpenScenarioAsync(mode, "counter");

		await frame.GetByTestId("increment").ClickAsync();
		await Assertions.Expect(frame.GetByTestId("count")).ToHaveTextAsync("1");
		await frame.GetByTestId("increment").ClickAsync();
		await Assertions.Expect(frame.GetByTestId("count")).ToHaveTextAsync("2");
		await AssertNoErrorsAsync();
	}

	[Theory]
	[MemberData(nameof(InteractiveModes))]
	public async Task Three_StateHasChanged_calls_in_one_handler_show_the_final_value(string mode)
	{
		var frame = await OpenScenarioAsync(mode, "batched");

		await frame.GetByTestId("click").ClickAsync();
		await Assertions.Expect(frame.GetByTestId("clicks")).ToHaveTextAsync("1");
		await frame.GetByTestId("click").ClickAsync();
		await Assertions.Expect(frame.GetByTestId("clicks")).ToHaveTextAsync("2");
		await AssertNoErrorsAsync();
	}

	[Theory]
	[MemberData(nameof(InteractiveModes))]
	public async Task Parent_rerenders_leave_the_child_unchanged(string mode)
	{
		var frame = await OpenScenarioAsync(mode, "avoidable");

		await frame.GetByTestId("rerender-parent").ClickAsync();
		await frame.GetByTestId("rerender-parent").ClickAsync();
		await Assertions.Expect(frame.GetByTestId("parent-clicks")).ToHaveTextAsync("2");
		await Assertions.Expect(frame.GetByTestId("child-label")).ToHaveTextAsync("unchanged");
		await AssertNoErrorsAsync();
	}
}
