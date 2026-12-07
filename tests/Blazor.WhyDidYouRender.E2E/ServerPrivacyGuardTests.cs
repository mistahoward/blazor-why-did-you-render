using System.Runtime.ExceptionServices;
using Blazor.WhyDidYouRender.Components;
using Blazor.WhyDidYouRender.Extensions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.RenderTree;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.JSInterop;

namespace Blazor.WhyDidYouRender.E2E;

/// <summary>
/// The browser console privacy guard on a real ASP.NET Core host. The unit tests can't reference ASP.NET Core, so
/// this is where a wrong name for its web host environment would show: the guard would fail open, and the server's
/// memory would reach every user's browser console again.
/// </summary>
public sealed class ServerPrivacyGuardTests
{
	private const int BrowserConsoleHeldBackEventId = 1106;
	private const int RenderEventId = 2000;

	/// <summary>The recording browser connection refuses to load the script, so Development warns once that it couldn't.</summary>
	private const int BrowserScriptFailedEventId = 1102;

	[Theory]
	[InlineData("Production", false)]
	[InlineData("Development", true)]
	public async Task A_server_writes_to_the_browser_console_only_in_development(string environment, bool expectsBrowserConsole)
	{
		var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = environment });
		builder.Logging.ClearProviders().AddFakeLogging();
		builder.Services.AddWhyDidYouRender(config => config.Output = Configuration.TrackingOutput.Both);
		builder.Services.AddScoped<RecordingJSRuntime>();
		builder.Services.AddScoped<IJSRuntime>(services => services.GetRequiredService<RecordingJSRuntime>());
		await using var app = builder.Build();
		await using var scope = app.Services.CreateAsyncScope();
		var logs = app.Services.GetFakeLogCollector();
		var js = scope.ServiceProvider.GetRequiredService<RecordingJSRuntime>();

		using var renderer = new InteractiveRenderer(scope.ServiceProvider, app.Services.GetRequiredService<ILoggerFactory>());
		await renderer.RenderAsync<Greeting>();

		Assert.Contains(logs.GetSnapshot(), r => r.Id.Id == RenderEventId);
		var heldBack = logs.GetSnapshot().Where(r => r.Id.Id == BrowserConsoleHeldBackEventId).ToList();
		if (expectsBrowserConsole)
		{
			Assert.Empty(heldBack);
			await js.WaitForCallAsync(TimeSpan.FromSeconds(10));
			await WaitForLogAsync(logs, BrowserScriptFailedEventId);
		}
		else
		{
			Assert.Single(heldBack);
			// Development shows a call arrives well within this, so none arriving means nothing was sent.
			await Task.Delay(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);
			Assert.Empty(js.Calls);
		}

		var records = logs.GetSnapshot();
		Assert.DoesNotContain(records, r => r.Level >= LogLevel.Error);
		int[] expectedWarnings = expectsBrowserConsole ? [BrowserScriptFailedEventId] : [];
		Assert.Equal(expectedWarnings, records.Where(r => r.Level == LogLevel.Warning).Select(r => r.Id.Id));
	}

	private static async Task WaitForLogAsync(FakeLogCollector logs, int eventId)
	{
		var deadline = DateTime.UtcNow.AddSeconds(10);
		while (!logs.GetSnapshot().Any(r => r.Id.Id == eventId))
		{
			if (DateTime.UtcNow > deadline)
				Assert.Fail($"No log record with event id {eventId} after 10 seconds.");
			await Task.Delay(50, TestContext.Current.CancellationToken);
		}
	}

	private sealed class Greeting : TrackedComponentBase
	{
		protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, "Hello");
	}

	// BL0006: an interactive renderer without a browser means subclassing Renderer, which lives in RenderTree. Only
	// this test class does it, and a Blazor release that changes Renderer breaks the build here first.
#pragma warning disable BL0006
	/// <summary>A renderer that says it's interactive, like Interactive Server's, so the browser console would apply.</summary>
	private sealed class InteractiveRenderer(IServiceProvider services, ILoggerFactory loggerFactory) : Renderer(services, loggerFactory)
	{
		public override Dispatcher Dispatcher { get; } = Dispatcher.CreateDefault();

		protected override RendererInfo RendererInfo { get; } = new("Server", isInteractive: true);

		/// <summary>Creates the component the way Blazor does, so its <c>[Inject]</c> properties are set.</summary>
		public Task RenderAsync<TComponent>()
			where TComponent : IComponent =>
			Dispatcher.InvokeAsync(() => RenderRootComponentAsync(AssignRootComponentId(InstantiateComponent(typeof(TComponent)))));

		protected override void HandleException(Exception exception) => ExceptionDispatchInfo.Capture(exception).Throw();

		protected override Task UpdateDisplayAsync(in RenderBatch renderBatch) => Task.CompletedTask;
	}
#pragma warning restore BL0006

	/// <summary>Records what the library asks of the browser, and answers nothing.</summary>
	private sealed class RecordingJSRuntime : IJSRuntime
	{
		private readonly TaskCompletionSource _called = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public List<string> Calls { get; } = [];

		public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
			InvokeAsync<TValue>(identifier, CancellationToken.None, args);

		public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args)
		{
			lock (Calls)
				Calls.Add(identifier);
			_called.TrySetResult();
			return ValueTask.FromException<TValue>(new JSException("Not a browser."));
		}

		public Task WaitForCallAsync(TimeSpan timeout) => _called.Task.WaitAsync(timeout, TestContext.Current.CancellationToken);
	}
}
