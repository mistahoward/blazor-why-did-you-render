using Microsoft.Playwright;

namespace Blazor.WhyDidYouRender.E2E;

/// <summary>
/// Behavior checks in every render mode: tracked components behave like ordinary ones, because
/// TrackedComponentBase takes over event handling and rendering. BrowserConsoleContractTests checks what the
/// library prints.
/// </summary>
public sealed class RenderModeTests(E2EAppFixture app) : E2ETest(app)
{
	public static TheoryData<string> InteractiveModes => ["server", "wasm", "auto", "auto-cached"];

	[Fact]
	public async Task Static_counter_renders_on_the_server_without_interactivity()
	{
		var frame = await OpenScenarioAsync("static", "counter");

		await Assertions.Expect(frame).ToHaveAttributeAsync("data-renderer", "Static");
		await Assertions.Expect(frame.GetByTestId("count")).ToHaveTextAsync("0");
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
