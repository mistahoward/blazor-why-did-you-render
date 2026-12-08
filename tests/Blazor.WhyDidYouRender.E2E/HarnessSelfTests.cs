using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace Blazor.WhyDidYouRender.E2E;

/// <summary>
/// Checks on the harness itself, so a passing "no errors" assertion means something.
/// </summary>
public sealed class HarnessSelfTests(E2EAppFixture app) : E2ETest(app)
{
	[Fact]
	public async Task Server_log_capture_sees_the_librarys_own_log_records()
	{
		Assert.SkipUnless(App.CanReadServerLogs, "The app runs in another process, so its log isn't captured here.");
		var frame = await OpenScenarioAsync("server", "counter");
		await frame.GetByTestId("increment").ClickAsync();
		await Assertions.Expect(frame.GetByTestId("count")).ToHaveTextAsync("1");

		// The library logs every tracked render on the server. If none arrive, the capture is broken,
		// and AssertNoErrorsAsync's check of the server log would pass without looking at anything.
		await WaitUntilAsync(
			() =>
				App
					.ServerLogs.GetSnapshot()
					.Any(r => r.Category?.StartsWith(WhyDidYouRenderLogCategoryPrefix, StringComparison.Ordinal) == true),
			"a log record from the library"
		);
		await AssertNoErrorsAsync();
	}

	[Fact]
	public async Task The_published_app_trims_the_library_and_the_one_in_this_process_does_not()
	{
		var library = new Regex(@"/_framework/Blazor\.WhyDidYouRender\.\w+\.wasm$");
		var response = await Page.RunAndWaitForResponseAsync(() => OpenScenarioAsync("wasm", "counter"), r => library.IsMatch(r.Url));

		// A class of constants, which the compiler copies to where they're used. So nothing needs it, and the trimmer removes it.
		var isUntrimmed = (await response.BodyAsync()).AsSpan().IndexOf("WhyDidYouRenderTelemetry"u8) >= 0;

		var isPublished = !App.CanReadServerLogs;
		Assert.Equal(isPublished, !isUntrimmed);
		await AssertNoErrorsAsync();
	}

	[Fact]
	public async Task A_library_warning_in_the_WebAssembly_console_fails_the_no_errors_check()
	{
		var frame = await OpenScenarioAsync("wasm", "library-warning");
		await frame.GetByTestId("warn").ClickAsync();
		await WaitUntilAsync(() => ConsoleMessages.Any(m => m.Text.Contains("Harness self-test warning.")), "the warning in the console");

		// Ends by expecting AssertNoErrorsAsync to fail, because this test makes the warning on purpose.
		var failure = await Assert.ThrowsAnyAsync<Exception>(AssertNoErrorsAsync);
		Assert.Contains("Harness self-test warning.", failure.Message);
	}

	[Fact]
	public async Task A_render_warning_in_the_WebAssembly_console_passes_the_no_errors_check()
	{
		var frame = await OpenScenarioAsync("wasm", "library-warning");
		await frame.GetByTestId("warn-render").ClickAsync();
		await WaitUntilAsync(
			() => ConsoleMessages.Any(m => m.Text.StartsWith($"warn: {WhyDidYouRenderRenderCategory}[", StringComparison.Ordinal)),
			"the render warning in the console"
		);

		// An avoidable render logs as a warning on purpose, so this one must not count as a library problem.
		await AssertNoErrorsAsync();
	}
}
