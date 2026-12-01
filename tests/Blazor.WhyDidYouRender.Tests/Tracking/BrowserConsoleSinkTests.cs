using System.Collections.Concurrent;
using System.Text.Json;
using Blazor.WhyDidYouRender.Configuration;
using Blazor.WhyDidYouRender.Tracking;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.JSInterop;
using Microsoft.JSInterop.Infrastructure;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

public class BrowserConsoleSinkTests
{
	private static readonly TrackingOptions _browserOn = TrackingOptions.From(
		new WhyDidYouRenderConfig { Output = TrackingOutput.BrowserConsole },
		false
	);
	private static readonly FakeSession _session = new("feedc0de");

	[Fact]
	public async Task Events_reach_the_script_in_order_and_everything_queued_during_a_call_goes_in_the_next_one()
	{
		var (sink, js, _) = CreateSink();
		var gate = js.Module.HoldCalls();
		sink.Write(Render(1), _session, _browserOn);
		await js.Module.WaitForCallsStartedAsync(1);

		for (var i = 2; i <= 4; i++)
			sink.Write(Render(i), _session, _browserOn);
		gate.SetResult();

		var batches = await js.Module.WaitForBatchesAsync(2);
		Assert.Equal(2, batches.Count);
		Assert.Equal(["Counter render #1"], batches[0].Events.Select(e => e.Title));
		Assert.Equal(["Counter render #2", "Counter render #3", "Counter render #4"], batches[1].Events.Select(e => e.Title));
		Assert.All(batches, b => Assert.Equal(0, b.Dropped));
		Assert.Equal([BrowserConsoleSink.ModulePath], js.Imports);
	}

	[Fact]
	public async Task A_warning_goes_to_the_browser_in_order_with_the_renders_and_static_ones_are_skipped()
	{
		var (sink, js, _) = CreateSink();
		var gate = js.Module.HoldCalls();
		sink.Write(Render(1), _session, _browserOn);
		await js.Module.WaitForCallsStartedAsync(1);

		sink.WriteWarning(Warnings.OffRendererThread(isInteractive: false), _session, _browserOn);
		sink.WriteWarning(Warnings.OffRendererThread(), _session, _browserOn);
		sink.Write(Render(2), _session, _browserOn);
		gate.SetResult();

		var batch = (await js.Module.WaitForBatchesAsync(2))[1];
		var warning = Assert.Single(batch.Warnings);
		Assert.Equal("Ticker called StateHasChanged from a background thread", warning.Title);
		Assert.Contains("await InvokeAsync(StateHasChanged)", warning.Advice);
		Assert.Equal(("feedc0de", "Server"), (warning.Session, warning.Renderer));
		Assert.Equal("Counter render #2", Assert.Single(batch.Events).Title);
	}

	[Fact]
	public async Task The_message_carries_the_formatted_render_and_the_session()
	{
		var (sink, js, _) = CreateSink();
		var render = Renders.Create(triggers: Renders.Event("IncrementCount"), stateChanges: [new("_count", 0, 1)]) with
		{
			RendererName = "Server",
		};

		sink.Write(render, _session, _browserOn);

		var message = Assert.Single(Assert.Single(await js.Module.WaitForBatchesAsync(1)).Events);
		Assert.Equal("necessary", message.Verdict);
		Assert.Equal("_count changed", message.Headline);
		Assert.Equal(["event: IncrementCount"], message.Triggers);
		Assert.Equal(("_count", "0", "1"), (message.Changes[0].Name, message.Changes[0].Previous, message.Changes[0].Current));
		Assert.Equal("feedc0de", message.Session);
		Assert.Equal("Server", message.Renderer);
		Assert.False(message.Minimal);
	}

	[Fact]
	public async Task Text_with_percent_signs_reaches_the_script_untouched()
	{
		var (sink, js, _) = CreateSink();

		sink.Write(Renders.Create(stateChanges: [new("_label", "50%", "100%c")]), _session, _browserOn);

		var change = Assert.Single(Assert.Single(Assert.Single(await js.Module.WaitForBatchesAsync(1)).Events).Changes);
		Assert.Equal(("\"50%\"", "\"100%c\""), (change.Previous, change.Current));
	}

	[Fact]
	public async Task Static_and_prerendered_renders_are_skipped()
	{
		var (sink, js, _) = CreateSink();

		sink.Write(Renders.Create() with { IsInteractive = false }, _session, _browserOn);
		sink.Write(Render(2) with { IsInteractive = true }, _session, _browserOn);

		var batch = Assert.Single(await js.Module.WaitForBatchesAsync(1));
		Assert.Equal("Counter render #2", Assert.Single(batch.Events).Title);
	}

	[Fact]
	public async Task When_the_queue_overflows_the_oldest_are_dropped_and_counted()
	{
		var (sink, js, _) = CreateSink(capacity: 3, maxBatch: 1);
		var gate = js.Module.HoldCalls();
		sink.Write(Render(1), _session, _browserOn);
		await js.Module.WaitForCallsStartedAsync(1);

		for (var i = 2; i <= 7; i++)
			sink.Write(Render(i), _session, _browserOn);
		gate.SetResult();

		var batches = await js.Module.WaitForBatchesAsync(4);
		Assert.Equal(
			["Counter render #1", "Counter render #5", "Counter render #6", "Counter render #7"],
			batches.SelectMany(b => b.Events).Select(e => e.Title)
		);
		Assert.Equal(3, batches.Sum(b => b.Dropped));
	}

	[Fact]
	public async Task A_disconnect_pauses_output_and_the_next_batch_reports_what_was_lost()
	{
		var (sink, js, logs) = CreateSink();
		js.Module.FailNextCall(new JSDisconnectedException("circuit gone"));

		sink.Write(Render(1), _session, _browserOn);
		await js.Module.WaitForCallsStartedAsync(1);
		sink.Write(Render(2), _session, _browserOn);

		var batch = Assert.Single(await js.Module.WaitForBatchesAsync(1));
		Assert.Equal("Counter render #2", Assert.Single(batch.Events).Title);
		Assert.Equal(1, batch.Dropped);
		Assert.Single(logs.GetSnapshot(), r => r.Id.Id == 1104 && r.Level == LogLevel.Debug);
	}

	[Fact]
	public async Task A_call_that_times_out_is_dropped_and_output_carries_on()
	{
		var (sink, js, _) = CreateSink(callTimeout: TimeSpan.FromMilliseconds(100));
		js.Module.HangNextCall();

		sink.Write(Render(1), _session, _browserOn);
		await js.Module.WaitForCallsStartedAsync(1);
		await Task.Delay(300);
		sink.Write(Render(2), _session, _browserOn);

		var batch = Assert.Single(await js.Module.WaitForBatchesAsync(1));
		Assert.Equal("Counter render #2", Assert.Single(batch.Events).Title);
		Assert.Equal(1, batch.Dropped);
	}

	[Fact]
	public async Task A_script_that_will_not_load_turns_browser_output_off_with_one_warning()
	{
		var (sink, js, logs) = CreateSink();
		js.ImportFailure = new JSException("Failed to fetch dynamically imported module");

		sink.Write(Render(1), _session, _browserOn);
		await WaitUntilAsync(() => logs.GetSnapshot().Any(r => r.Id.Id == 1102));
		sink.Write(Render(2), _session, _browserOn);

		Assert.False(sink.IsEnabled(_browserOn));
		Assert.Single(js.Imports);
		var warning = Assert.Single(logs.GetSnapshot(), r => r.Id.Id == 1102);
		Assert.Equal(LogLevel.Warning, warning.Level);
		Assert.Contains(BrowserConsoleSink.ModulePath, warning.Message);
	}

	[Fact]
	public async Task Static_rendering_turns_browser_output_off_quietly()
	{
		// IJSRuntime throws InvalidOperationException when there's no browser connection to call.
		var (sink, js, logs) = CreateSink();
		js.ImportFailure = new InvalidOperationException("JavaScript interop calls cannot be issued at this time.");

		sink.Write(Render(1), _session, _browserOn);
		await WaitUntilAsync(() => logs.GetSnapshot().Any(r => r.Id.Id == 1105));

		Assert.False(sink.IsEnabled(_browserOn));
		Assert.DoesNotContain(logs.GetSnapshot(), r => r.Level >= LogLevel.Warning);
	}

	[Fact]
	public async Task Without_an_IJSRuntime_the_sink_turns_itself_off_without_throwing()
	{
		var services = new ServiceCollection().BuildServiceProvider();
		var sink = new BrowserConsoleSink(services, LoggerFactory.Create(_ => { }));

		sink.Write(Render(1), _session, _browserOn);
		await WaitUntilAsync(() => !sink.IsEnabled(_browserOn));
	}

	[Fact]
	public async Task Disposing_mid_call_returns_at_once_and_survives_a_dead_browser()
	{
		var (sink, js, _) = CreateSink();
		sink.Write(Render(1), _session, _browserOn);
		await js.Module.WaitForBatchesAsync(1);
		js.Module.HangNextCall();
		js.Module.DisposeFailure = new JSDisconnectedException("circuit gone");
		sink.Write(Render(2), _session, _browserOn);
		await js.Module.WaitForCallsStartedAsync(2);

		var dispose = sink.DisposeAsync().AsTask();
		var finished = await Task.WhenAny(dispose, Task.Delay(TimeSpan.FromSeconds(2)));

		Assert.Same(dispose, finished);
		await dispose;
		Assert.True(js.Module.WasDisposed);
	}

	[Fact]
	public async Task A_scope_disposed_synchronously_still_disposes_the_sink()
	{
		// A scoped service that only implements IAsyncDisposable makes a synchronous scope Dispose throw.
		var js = new FakeJSRuntime();
		var services = new ServiceCollection()
			.AddSingleton<IJSRuntime>(js)
			.AddSingleton<ILoggerFactory>(LoggerFactory.Create(_ => { }))
			.AddScoped<BrowserConsoleSink>()
			.BuildServiceProvider();
		var scope = services.CreateScope();
		var sink = scope.ServiceProvider.GetRequiredService<BrowserConsoleSink>();
		sink.Write(Render(1), _session, _browserOn);
		await js.Module.WaitForBatchesAsync(1);

		scope.Dispose();

		await WaitUntilAsync(() => js.Module.WasDisposed);
	}

	[Fact]
	public void The_sink_follows_the_BrowserConsole_output_flag()
	{
		var (sink, _, _) = CreateSink();

		Assert.True(sink.IsEnabled(_browserOn));
		Assert.False(sink.IsEnabled(TrackingOptions.From(new WhyDidYouRenderConfig { Output = TrackingOutput.Console }, false)));
	}

	[Fact]
	public async Task Minimal_verbosity_asks_the_script_for_a_single_line()
	{
		var (sink, js, _) = CreateSink();
		var minimal = TrackingOptions.From(
			new WhyDidYouRenderConfig { Output = TrackingOutput.BrowserConsole, Verbosity = TrackingVerbosity.Minimal },
			false
		);

		sink.Write(Render(1), _session, minimal);

		Assert.True(Assert.Single(Assert.Single(await js.Module.WaitForBatchesAsync(1)).Events).Minimal);
	}

	private static RenderEvent Render(int number) => Renders.Create() with { RenderNumber = number };

	private static (BrowserConsoleSink Sink, FakeJSRuntime Js, FakeLogCollector Logs) CreateSink(
		int capacity = 500,
		int maxBatch = 100,
		TimeSpan? callTimeout = null
	)
	{
		var js = new FakeJSRuntime();
		var logs = new FakeLogCollector();
		var services = new ServiceCollection().AddSingleton<IJSRuntime>(js).BuildServiceProvider();
		var loggerFactory = LoggerFactory.Create(builder =>
			builder.SetMinimumLevel(LogLevel.Trace).AddProvider(new FakeLoggerProvider(logs))
		);
		var sink = new BrowserConsoleSink(services, loggerFactory, capacity, maxBatch, callTimeout ?? TimeSpan.FromSeconds(5));
		return (sink, js, logs);
	}

	private static async Task WaitUntilAsync(Func<bool> condition)
	{
		var deadline = DateTime.UtcNow.AddSeconds(5);
		while (!condition())
		{
			if (DateTime.UtcNow > deadline)
				Assert.Fail("Timed out after 5 seconds.");
			await Task.Delay(10);
		}
	}

	/// <summary>An IJSRuntime that hands out one fake module and records the imports asked for.</summary>
	private sealed class FakeJSRuntime : IJSRuntime
	{
		private readonly ConcurrentQueue<string> _imports = new();

		public FakeModule Module { get; } = new();

		public Exception? ImportFailure { get; set; }

		public IReadOnlyCollection<string> Imports => _imports;

		public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
			InvokeAsync<TValue>(identifier, CancellationToken.None, args);

		public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args)
		{
			Assert.Equal("import", identifier);
			_imports.Enqueue((string)args![0]!);
			return ImportFailure is null ? ValueTask.FromResult((TValue)(object)Module) : ValueTask.FromException<TValue>(ImportFailure);
		}
	}

	/// <summary>The script, faked: records each logBatch call, and can hold, fail or hang the next one.</summary>
	private sealed class FakeModule : IJSObjectReference
	{
		private readonly ConcurrentQueue<BrowserBatch> _batches = new();
		private readonly ConcurrentQueue<Func<CancellationToken, Task>> _nextCalls = new();
		private int _callsStarted;

		public Exception? DisposeFailure { get; set; }

		public bool WasDisposed { get; private set; }

		public TaskCompletionSource HoldCalls()
		{
			var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			_nextCalls.Enqueue(_ => gate.Task);
			return gate;
		}

		public void FailNextCall(Exception exception) => _nextCalls.Enqueue(_ => Task.FromException(exception));

		public void HangNextCall() => _nextCalls.Enqueue(token => Task.Delay(Timeout.Infinite, token));

		public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
			InvokeAsync<TValue>(identifier, CancellationToken.None, args);

		public async ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args)
		{
			Assert.Equal("logBatch", identifier);
			Interlocked.Increment(ref _callsStarted);
			if (_nextCalls.TryDequeue(out var before))
				await before(cancellationToken);
			_batches.Enqueue(JsonSerializer.Deserialize((string)args![0]!, BrowserConsoleJsonContext.Default.BrowserBatch)!);
			return default!;
		}

		public async Task<List<BrowserBatch>> WaitForBatchesAsync(int count)
		{
			await WaitUntilAsync(() => _batches.Count >= count);
			return [.. _batches];
		}

		public Task WaitForCallsStartedAsync(int count) => WaitUntilAsync(() => Volatile.Read(ref _callsStarted) >= count);

		public ValueTask DisposeAsync()
		{
			WasDisposed = true;
			return DisposeFailure is null ? ValueTask.CompletedTask : ValueTask.FromException(DisposeFailure);
		}
	}
}
