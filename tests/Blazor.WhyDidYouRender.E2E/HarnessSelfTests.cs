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
		await WaitForAsync(() =>
			App
				.ServerLogs.GetSnapshot()
				.Any(r => r.Category?.StartsWith(WhyDidYouRenderLogCategoryPrefix, StringComparison.Ordinal) == true)
		);
	}

	private static async Task WaitForAsync(Func<bool> condition)
	{
		var deadline = DateTime.UtcNow.AddSeconds(10);
		while (!condition())
		{
			if (DateTime.UtcNow > deadline)
				Assert.Fail("Timed out after 10 seconds.");
			await Task.Delay(100, TestContext.Current.CancellationToken);
		}
	}
}
