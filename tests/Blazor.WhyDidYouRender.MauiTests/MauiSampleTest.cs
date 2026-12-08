using System.Collections.Concurrent;
using System.Diagnostics;
using Blazor.WhyDidYouRender.E2E;
using Microsoft.Playwright;

// Every test's app uses the same WebView2 data folder, so they take turns.
[assembly: Xunit.v3.Parallelization(Mode = Xunit.Sdk.ParallelMode.None)]

namespace Blazor.WhyDidYouRender.MauiTests;

/// <summary>
/// Starts the built MAUI sample for each test and connects Playwright to its WebView through Chromium's remote debugging
/// port, which .github/workflows/maui.yml turns on. A failed test leaves its trace, a picture of the desktop and the
/// app's output in the test-results folder.
/// </summary>
public abstract class MauiSampleTest : IAsyncLifetime
{
	private static readonly string Exe =
		Environment.GetEnvironmentVariable("MAUI_SAMPLE_EXE")
		?? throw new InvalidOperationException("Set MAUI_SAMPLE_EXE to the built sample's .exe. maui.yml shows the whole setup.");

	// Where WebView2 keeps its data when the app doesn't say: next to the .exe.
	private static readonly string WebViewData = $"{Exe}.WebView2";

	private readonly ConcurrentQueue<string> _appOutput = new();
	private readonly ConcurrentQueue<string> _pageErrors = new();
	private readonly ConcurrentQueue<ConsoleEntry> _consoleMessages = new();
	private Process? _app;
	private IPlaywright? _playwright;

	/// <summary>Set once its trace is being recorded.</summary>
	protected IPage Page { get; private set; } = default!;

	protected ILocator MenuLinks => Page.Locator(".sample-links a");

	public async ValueTask InitializeAsync()
	{
		// An old folder has an old port in it. Deleting it also waits for the last test's WebView2 to let go of it.
		await WaitUntilAsync(
			() =>
			{
				Directory.CreateDirectory(WebViewData).Delete(recursive: true);
				return true;
			},
			() => $"{WebViewData} is still in use"
		);

		_app = Process.Start(new ProcessStartInfo(Exe) { RedirectStandardOutput = true, RedirectStandardError = true })!;
		_app.OutputDataReceived += (_, line) => _appOutput.Enqueue(line.Data ?? "");
		_app.ErrorDataReceived += (_, line) => _appOutput.Enqueue(line.Data ?? "");
		_app.BeginOutputReadLine();
		_app.BeginErrorReadLine();

		string? port = null;
		var portFile = Path.Combine(WebViewData, "EBWebView", "DevToolsActivePort");
		await WaitUntilAsync(() => (port = File.ReadLines(portFile).FirstOrDefault()) is not null, () => "there's no debugging port");
		_playwright = await Playwright.CreateAsync();
		var webView = await _playwright.Chromium.ConnectOverCDPAsync($"http://127.0.0.1:{port}");
		var context = webView.Contexts[0];
		context.SetDefaultTimeout(15_000);
		Assertions.SetDefaultExpectTimeout(15_000);
		await context.Tracing.StartAsync(new() { Screenshots = true, Snapshots = true });
		await WaitUntilAsync(() => context.Pages.Count > 0, () => "the WebView has no page");
		Page = context.Pages[0];
		Page.PageError += (_, error) => _pageErrors.Enqueue(error);
		Page.Console += (_, message) => _consoleMessages.Enqueue(ConsoleEntry.From(message));
		await Assertions.Expect(Page.Locator("h1")).ToBeVisibleAsync();
		// The first load may have started before anyone was listening.
		await Page.ReloadAsync();
		await Assertions.Expect(Page.Locator("h1")).ToBeVisibleAsync();
	}

	public async ValueTask DisposeAsync()
	{
		try
		{
			if (TestContext.Current.TestState?.Result is not TestResult.Passed)
				await SaveFailureAsync().WaitAsync(TimeSpan.FromMinutes(1));
		}
		finally
		{
			// Whatever went wrong above, an app that's left running would fail every test after this one.
			_app?.Kill(entireProcessTree: true);
			_app?.Dispose();
			_playwright?.Dispose();
		}
	}

	protected Task OpenPageAsync(string link) => MenuLinks.GetByText(link, new() { Exact = true }).ClickAsync();

	/// <summary>Waits for a whole console group whose title starts with <paramref name="title"/>, such as "Counter render #2 necessary".</summary>
	protected async Task<ConsoleGroup> WaitForGroupAsync(string title)
	{
		var shownTitle = $"[WhyDidYouRender] {title} ";
		ShownConsoleMessage[] shown = [];
		ConsoleGroup? group = null;
		await WaitUntilAsync(
			async () =>
			{
				shown = await ShownConsoleAsync();
				var start = Array.FindIndex(shown, m => m.Type == "startGroupCollapsed" && m.Text.StartsWith(shownTitle));
				var end = start < 0 ? -1 : Array.FindIndex(shown, start, m => m.Type == "endGroup");
				group = end < 0 ? null : new(shown[start], shown[(start + 1)..end]);
				return group is not null;
			},
			() => $"no console group \"{title}\" in:\n{string.Join('\n', shown.Select(m => $"{m.Type}: {m.Text}"))}"
		);
		return group!;
	}

	protected Task<ShownConsoleMessage[]> ShownConsoleAsync() =>
		Task.WhenAll(_consoleMessages.Select(async m => new ShownConsoleMessage(m.Type, await m.ShownTextAsync(), m)));

	protected async Task AssertNoErrorsAsync()
	{
		await Assertions.Expect(Page.Locator("#blazor-error-ui")).ToBeHiddenAsync();
		string[] errors = [.. _pageErrors, .. _consoleMessages.Where(m => m.Type == "error").Select(m => $"{m.Text} ({m.Location})")];
		Assert.True(errors.Length == 0, string.Join('\n', errors));
	}

	private Task WaitUntilAsync(Func<bool> condition, Func<string> problem) => WaitUntilAsync(() => Task.FromResult(condition()), problem);

	/// <summary>Checks <paramref name="condition"/> every 100 ms, for up to 30 seconds or until the app has exited.</summary>
	private async Task WaitUntilAsync(Func<Task<bool>> condition, Func<string> problem)
	{
		var deadline = DateTime.UtcNow.AddSeconds(30);
		while (true)
		{
			try
			{
				if (await condition())
					return;
			}
			catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // A file that's missing or in use: not yet.

			if (_app is { HasExited: true })
				Assert.Fail($"The app exited with 0x{_app.ExitCode:X8}: {problem()}");
			if (DateTime.UtcNow > deadline)
				Assert.Fail($"After 30 seconds, {problem()}");
			await Task.Delay(100, TestContext.Current.CancellationToken);
		}
	}

	private async Task SaveFailureAsync()
	{
		var testName = TestContext.Current.TestMethod?.MethodName ?? "unknown-test";
		var folder = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, "test-results", testName)).FullName;
		var state = _app is { HasExited: true } ? $"The app exited with 0x{_app.ExitCode:X8}." : "The app was still running.";
		await File.WriteAllLinesAsync(Path.Combine(folder, "app-output.txt"), [state, .. _appOutput]);
		var takePicture = $"""
			Add-Type -AssemblyName System.Windows.Forms, System.Drawing
			$screen = [Windows.Forms.SystemInformation]::VirtualScreen
			$picture = New-Object Drawing.Bitmap $screen.Width, $screen.Height
			[Drawing.Graphics]::FromImage($picture).CopyFromScreen($screen.Location, [Drawing.Point]::Empty, $screen.Size)
			$picture.Save('{Path.Combine(folder, "desktop.png")}')
			""";
		using (var powershell = Process.Start("powershell", ["-NoProfile", "-Command", takePicture]))
			powershell.WaitForExit(TimeSpan.FromSeconds(30));
		if (Page is not null && _app is { HasExited: false })
			await Page.Context.Tracing.StopAsync(new() { Path = Path.Combine(folder, "trace.zip") });
	}
}
