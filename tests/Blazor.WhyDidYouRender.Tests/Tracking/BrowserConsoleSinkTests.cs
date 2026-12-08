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

	/// <summary>Only how long a broken test hangs. Nothing here takes long, so a slow machine doesn't reach it.</summary>
	private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(30);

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
		Assert.Equal(["Counter render #1"], RendersIn(batches[0]).Select(e => e.Title));
		Assert.Equal(["Counter render #2", "Counter render #3", "Counter render #4"], RendersIn(batches[1]).Select(e => e.Title));
		Assert.All(batches, b => Assert.Null(b.DroppedNote));
		Assert.Equal([BrowserConsoleSink.ModulePath], js.Imports);
	}

	[Fact]
	public async Task A_warning_goes_to_the_browser_in_order_with_the_renders_and_static_ones_are_skipped()
	{
		var (sink, js, _) = CreateSink();
		var gate = js.Module.HoldCalls();
		sink.Write(Render(1), _session, _browserOn);
		await js.Module.WaitForCallsStartedAsync(1);

		sink.Write(Render(2), _session, _browserOn);
		sink.WriteWarning(Warnings.OffRendererThread(isInteractive: false), _session, _browserOn);
		sink.WriteWarning(Warnings.OffRendererThread(), _session, _browserOn);
		sink.Write(Render(3), _session, _browserOn);
		gate.SetResult();

		var batch = (await js.Module.WaitForBatchesAsync(2))[1];
		Assert.Equal(
			["Counter render #2", "Ticker called StateHasChanged from a background thread", "Counter render #3"],
			batch.Entries.Select(e => e.Render?.Title ?? e.Warning?.Title)
		);
		var warning = batch.Entries[1].Warning!;
		Assert.Contains("await InvokeAsync(StateHasChanged)", warning.Advice);
		Assert.Equal("session feedc0de · Server", warning.Footer);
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

		var message = Assert.Single(RendersIn(Assert.Single(await js.Module.WaitForBatchesAsync(1))));
		Assert.Equal((RenderVerdict.Necessary, "necessary"), (message.Verdict, message.VerdictText));
		Assert.Equal(RenderSeverity.Info, message.Severity);
		var details = message.Details!;
		Assert.Equal("_count changed", details.Headline);
		Assert.Equal(new("Asked for by:", "event: IncrementCount"), details.Triggers);
		Assert.Equal(("_count", "0", "1"), (details.Changes[0].Name, details.Changes[0].Previous, details.Changes[0].Current));
		Assert.Equal("session feedc0de · Server", details.Footer);
	}

	[Fact]
	public async Task A_frequent_avoidable_render_with_more_changes_than_the_limit_is_worded_before_it_is_sent()
	{
		var (sink, js, _) = CreateSink();
		var options = TrackingOptions.From(
			new WhyDidYouRenderConfig { Output = TrackingOutput.BrowserConsole, MaxChangesListed = 1 },
			false
		);
		var render = Renders.Create(
			RenderVerdict.Avoidable,
			triggers: Renders.Event("Save", stateHasChangedCalls: 1),
			stateChanges: [new("_a", 0, 1), new("_b", 0, 1), new("_c", 0, 1)],
			duration: TimeSpan.FromMilliseconds(1.5),
			isFrequent: true,
			rendersInLastSecond: 9
		);

		sink.Write(render, _session, options);

		var message = Assert.Single(RendersIn(Assert.Single(await js.Module.WaitForBatchesAsync(1))));
		Assert.Equal(RenderSeverity.Warning, message.Severity);
		Assert.Equal("(1.5 ms, frequent: 9 renders in the last second)", message.Timing);
		Assert.Equal("…and 2 more", message.Details?.MoreChanges);
		Assert.Equal("Tip:", message.Details?.Tip?.Label);
		Assert.Equal("session feedc0de", message.Details?.Footer);
	}

	[Fact]
	public async Task With_a_limit_of_0_the_script_gets_the_count_and_no_changes()
	{
		var (sink, js, _) = CreateSink();
		var options = _browserOn with { MaxChangesListed = 0 };

		sink.Write(Renders.Create(stateChanges: [new("_a", 0, 1), new("_b", 0, 1)]), _session, options);

		var details = Assert.Single(RendersIn(Assert.Single(await js.Module.WaitForBatchesAsync(1)))).Details!;
		Assert.Empty(details.Changes);
		Assert.Equal("2 parameters or fields not listed", details.MoreChanges);
	}

	[Fact]
	public async Task Text_with_percent_signs_reaches_the_script_untouched()
	{
		var (sink, js, _) = CreateSink();

		sink.Write(Renders.Create(stateChanges: [new("_label", "50%", "100%c")]), _session, _browserOn);

		var change = Assert.Single(Assert.Single(RendersIn(Assert.Single(await js.Module.WaitForBatchesAsync(1)))).Details!.Changes);
		Assert.Equal(("\"50%\"", "\"100%c\""), (change.Previous, change.Current));
	}

	[Fact]
	public async Task A_value_that_changes_after_the_write_is_sent_as_it_was()
	{
		var (sink, js, _) = CreateSink();
		var gate = js.HoldImport();
		var value = new ChangingValue { Text = "before" };

		sink.Write(Renders.Create(stateChanges: [new("_value", null, value)]), _session, _browserOn);
		value.Text = "after";
		gate.SetResult();

		var message = Assert.Single(RendersIn(Assert.Single(await js.Module.WaitForBatchesAsync(1))));
		Assert.Equal("before", Assert.Single(message.Details!.Changes).Current);
	}

	private sealed class ChangingValue : IFormattable
	{
		public required string Text { get; set; }

		public string ToString(string? format, IFormatProvider? formatProvider) => Text;
	}

	[Fact]
	public async Task Static_and_prerendered_renders_are_skipped()
	{
		var (sink, js, _) = CreateSink();

		sink.Write(Renders.Create() with { IsInteractive = false }, _session, _browserOn);
		sink.Write(Render(2) with { IsInteractive = true }, _session, _browserOn);

		var batch = Assert.Single(await js.Module.WaitForBatchesAsync(1));
		Assert.Equal("Counter render #2", Assert.Single(RendersIn(batch)).Title);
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
			batches.SelectMany(RendersIn).Select(e => e.Title)
		);
		Assert.Equal(
			"3 message(s) weren't shown: the browser couldn't be reached, or too many arrived at once.",
			Assert.Single(batches, b => b.DroppedNote is not null).DroppedNote
		);
		Assert.All(batches, b => Assert.Equal("A render or warning couldn't be shown in full:", b.FailureNote));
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
		Assert.Equal("Counter render #2", Assert.Single(RendersIn(batch)).Title);
		Assert.StartsWith("1 message(s) weren't shown", batch.DroppedNote);
		Assert.Single(logs.GetSnapshot(), r => r.Id.Id == 1104 && r.Level == LogLevel.Debug);
	}

	[Fact]
	public async Task A_call_that_times_out_is_dropped_and_output_carries_on()
	{
		var (sink, js, logs) = CreateSink(callTimeout: TimeSpan.FromMilliseconds(100));
		js.Module.HangNextCall();

		sink.Write(Render(1), _session, _browserOn);
		await js.Module.WaitForCallsStartedAsync(1);
		await PausedAsync(logs);
		sink.Write(Render(2), _session, _browserOn);

		var batch = Assert.Single(await js.Module.WaitForBatchesAsync(1));
		Assert.Equal("Counter render #2", Assert.Single(RendersIn(batch)).Title);
		Assert.StartsWith("1 message(s) weren't shown", batch.DroppedNote);
	}

	[Fact]
	public async Task A_script_that_will_not_load_turns_browser_output_off_with_one_warning()
	{
		var (sink, js, logs) = CreateSink();
		js.ImportFailure = new JSException("Failed to fetch dynamically imported module");

		sink.Write(Render(1), _session, _browserOn);
		await LoopEndedAsync(sink);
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
		await LoopEndedAsync(sink);

		Assert.False(sink.IsEnabled(_browserOn));
		Assert.Single(logs.GetSnapshot(), r => r.Id.Id == 1105);
		Assert.DoesNotContain(logs.GetSnapshot(), r => r.Level >= LogLevel.Warning);
	}

	[Fact]
	public async Task Without_an_IJSRuntime_the_sink_turns_itself_off_without_throwing()
	{
		var services = new ServiceCollection().BuildServiceProvider();
		var sink = new BrowserConsoleSink(services, LoggerFactory.Create(_ => { }));

		sink.Write(Render(1), _session, _browserOn);
		await LoopEndedAsync(sink);

		Assert.False(sink.IsEnabled(_browserOn));
	}

	[Fact]
	public async Task Disposing_mid_call_returns_at_once_and_survives_a_dead_browser()
	{
		var (sink, js, logs) = CreateSink();
		sink.Write(Render(1), _session, _browserOn);
		await js.Module.WaitForBatchesAsync(1);
		var gate = js.Module.HoldCalls();
		js.Module.DisposeFailure = new JSDisconnectedException("circuit gone");
		sink.Write(Render(2), _session, _browserOn);
		await js.Module.WaitForCallsStartedAsync(2);

		// The call doesn't end until the gate is set, so this only returns if it doesn't wait for the call.
		await sink.DisposeAsync().AsTask().WaitAsync(_timeout);

		Assert.True(js.Module.WasDisposed);
		Assert.False(sink.Loop.IsCompleted);
		gate.SetResult();
		await LoopEndedAsync(sink);
		Assert.Equal(1, js.Module.Disposals);
		Assert.Empty(logs.GetSnapshot());
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task Disposing_mid_call_cancels_the_call(bool isAsyncDispose)
	{
		// The call never times out by itself, so only the cancellation can end it, and the loop with it.
		var (sink, js, logs) = CreateSink(callTimeout: Timeout.InfiniteTimeSpan);
		js.Module.HangNextCall();
		sink.Write(Render(1), _session, _browserOn);
		await js.Module.WaitForCallsStartedAsync(1);

		if (isAsyncDispose)
			await sink.DisposeAsync();
		else
			sink.Dispose();

		await LoopEndedAsync(sink);
		Assert.Empty(logs.GetSnapshot());
	}

	[Theory]
	[InlineData(false, typeof(JSException))]
	[InlineData(false, typeof(JSDisconnectedException))]
	[InlineData(false, typeof(InvalidOperationException))]
	[InlineData(true, typeof(JSException))]
	[InlineData(true, typeof(JSDisconnectedException))]
	[InlineData(true, typeof(InvalidOperationException))]
	[InlineData(true, typeof(OperationCanceledException))]
	public async Task A_call_that_fails_because_the_session_ended_logs_nothing(bool isImport, Type exceptionType)
	{
		var (sink, js, logs) = CreateSink();
		var gate = isImport ? js.HoldImport() : js.Module.HoldCalls();
		sink.Write(Render(1), _session, _browserOn);
		await (isImport ? js.WaitForImportAsync() : js.Module.WaitForCallsStartedAsync(1));

		await sink.DisposeAsync();
		gate.SetException((Exception)Activator.CreateInstance(exceptionType, "the circuit ended")!);

		await LoopEndedAsync(sink);
		Assert.Empty(logs.GetSnapshot());
	}

	[Fact]
	public async Task A_call_that_fails_while_the_session_is_alive_turns_browser_output_off_with_one_warning()
	{
		var (sink, js, logs) = CreateSink();
		js.Module.FailNextCall(new JSException("logBatch is not a function"));

		sink.Write(Render(1), _session, _browserOn);
		await LoopEndedAsync(sink);

		Assert.False(sink.IsEnabled(_browserOn));
		var warning = Assert.Single(logs.GetSnapshot());
		Assert.Equal((1103, LogLevel.Warning), (warning.Id.Id, warning.Level));
	}

	[Fact]
	public async Task A_scope_that_is_gone_before_the_first_call_turns_browser_output_off_quietly()
	{
		// A scope stops handing out services before it disposes the ones it made, this sink among them.
		var (loggerFactory, logs) = CollectedLogs.Create();
		var scope = new ServiceCollection().AddSingleton<IJSRuntime>(new FakeJSRuntime()).BuildServiceProvider().CreateScope();
		var sink = new BrowserConsoleSink(scope.ServiceProvider, loggerFactory);
		scope.Dispose();

		sink.Write(Render(1), _session, _browserOn);
		await LoopEndedAsync(sink);

		Assert.False(sink.IsEnabled(_browserOn));
		Assert.DoesNotContain(logs.GetSnapshot(), r => r.Level >= LogLevel.Warning);
		Assert.Single(logs.GetSnapshot(), r => r.Id.Id == 1105 && r.Level == LogLevel.Debug);
	}

	[Fact]
	public async Task A_scope_that_is_gone_because_the_session_ended_logs_nothing()
	{
		var (loggerFactory, logs) = CollectedLogs.Create();
		var services = new EndingScope();
		var sink = new BrowserConsoleSink(services, loggerFactory);
		services.OnGetService = sink.Dispose;

		sink.Write(Render(1), _session, _browserOn);
		await LoopEndedAsync(sink);

		Assert.True(services.WasAsked);
		Assert.Empty(logs.GetSnapshot());
	}

	[Fact]
	public async Task Output_carries_on_after_a_pause_that_could_not_be_logged()
	{
		var (sink, js, _) = CreateSink(loggerFactory: RenderTrackingSessionTests.LoggerFactoryThrowingFrom(LogLevel.Debug));
		js.Module.FailNextCall(new JSDisconnectedException("circuit gone"));

		sink.Write(Render(1), _session, _browserOn);
		await js.Module.WaitForCallsStartedAsync(1);
		sink.Write(Render(2), _session, _browserOn);

		var batch = Assert.Single(await js.Module.WaitForBatchesAsync(1));
		Assert.Equal("Counter render #2", Assert.Single(RendersIn(batch)).Title);
		Assert.StartsWith("1 message(s) weren't shown", batch.DroppedNote);
	}

	[Theory]
	[InlineData(true, typeof(JSException))]
	[InlineData(true, typeof(InvalidOperationException))]
	[InlineData(false, typeof(JSException))]
	public async Task A_failure_that_could_not_be_logged_still_turns_browser_output_off(bool isImport, Type exceptionType)
	{
		var (sink, js, _) = CreateSink(loggerFactory: RenderTrackingSessionTests.LoggerFactoryThrowingFrom(LogLevel.Debug));
		var failure = (Exception)Activator.CreateInstance(exceptionType, "broken")!;
		if (isImport)
			js.ImportFailure = failure;
		else
			js.Module.FailNextCall(failure);

		sink.Write(Render(1), _session, _browserOn);
		await LoopEndedAsync(sink);

		Assert.False(sink.IsEnabled(_browserOn));
	}

	[Fact]
	public async Task Without_a_logger_renders_still_reach_the_browser()
	{
		var (sink, js, _) = CreateSink(loggerFactory: new BrokenLoggerFactory());

		sink.Write(Render(1), _session, _browserOn);

		Assert.Single(await js.Module.WaitForBatchesAsync(1));
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task A_module_that_arrives_after_the_session_ended_is_released_once_and_never_called(bool isAsyncDispose)
	{
		var (sink, js, logs) = CreateSink();
		var gate = js.HoldImport();
		sink.Write(Render(1), _session, _browserOn);
		await js.WaitForImportAsync();

		if (isAsyncDispose)
			await sink.DisposeAsync();
		else
			sink.Dispose();
		Assert.Equal(0, js.Module.Disposals);
		gate.SetResult();

		await LoopEndedAsync(sink);
		Assert.Equal(1, js.Module.Disposals);
		Assert.Equal(0, js.Module.CallsStarted);
		Assert.Empty(logs.GetSnapshot());
	}

	[Fact]
	public async Task A_module_that_arrives_as_the_session_ends_is_released_exactly_once()
	{
		for (var i = 0; i < 100; i++)
		{
			var (sink, js, logs) = CreateSink();
			var gate = js.HoldImport();
			sink.Write(Render(1), _session, _browserOn);
			await js.WaitForImportAsync();

			await Task.WhenAll(Task.Run(gate.SetResult), Task.Run(async () => await sink.DisposeAsync()));

			await LoopEndedAsync(sink);
			Assert.Equal(1, js.Module.Disposals);
			Assert.Empty(logs.GetSnapshot());
		}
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

		await js.Module.WaitForDisposalAsync();
	}

	[Fact]
	public void The_sink_follows_the_BrowserConsole_output_flag()
	{
		var (sink, _, _) = CreateSink();

		Assert.True(sink.IsEnabled(_browserOn));
		Assert.False(sink.IsEnabled(TrackingOptions.From(new WhyDidYouRenderConfig { Output = TrackingOutput.Console }, false)));
	}

	[Fact]
	public async Task Minimal_verbosity_sends_the_script_only_the_line_it_draws()
	{
		var (sink, js, _) = CreateSink();
		var minimal = TrackingOptions.From(
			new WhyDidYouRenderConfig { Output = TrackingOutput.BrowserConsole, Verbosity = TrackingVerbosity.Minimal },
			false
		);

		var render = Renders.Create(
			RenderVerdict.Avoidable,
			triggers: Renders.Event("Save"),
			stateChanges: [new("_count", 0, 1)],
			duration: TimeSpan.FromMilliseconds(1.5)
		);
		sink.Write(render, _session, minimal);

		var entry = Assert.Single(Assert.Single(await js.Module.WaitForBatchesAsync(1)).Entries);
		var sent = JsonSerializer.SerializeToElement(entry.Render!, BrowserConsoleJsonContext.Default.BrowserRenderMessage);
		Assert.Equal(
			["Counter render #3", "Avoidable", "avoidable", "Warning", "(1.5 ms)"],
			sent.EnumerateObject().Select(p => p.Value).Where(v => v.ValueKind != JsonValueKind.Null).Select(v => v.ToString())
		);
	}

	public enum BrowserFailure
	{
		ScriptWillNotLoad,
		CallFails,
		NoBrowserConnection,
		NoJSRuntime,
	}

	[Theory]
	[InlineData(BrowserFailure.ScriptWillNotLoad)]
	[InlineData(BrowserFailure.CallFails)]
	[InlineData(BrowserFailure.NoBrowserConnection)]
	[InlineData(BrowserFailure.NoJSRuntime)]
	public async Task In_WebAssembly_with_both_outputs_whatever_turns_the_browser_console_off_sends_the_rest_to_the_logger(
		BrowserFailure failure
	)
	{
		var outputs = new Outputs(TrackingOutput.Both, isBrowser: true, hasJSRuntime: failure != BrowserFailure.NoJSRuntime);
		if (failure == BrowserFailure.CallFails)
			outputs.Js.Module.FailNextCall(new JSException("logBatch is not a function"));
		else if (failure == BrowserFailure.NoBrowserConnection)
			outputs.Js.ImportFailure = new InvalidOperationException("JavaScript interop calls cannot be issued at this time.");
		else
			outputs.Js.ImportFailure = new JSException("Failed to fetch dynamically imported module");
		outputs.Write(Render(1));
		await LoopEndedAsync(outputs.BrowserConsole);

		outputs.Write(Render(2));
		outputs.WriteWarning(Warnings.OffRendererThread());
		outputs.Write(Render(3));

		Assert.Equal([(2000, "2"), (2100, null), (2000, "3")], outputs.Logged());
	}

	[Theory]
	[InlineData(TrackingOutput.BrowserConsole, true, 0)]
	[InlineData(TrackingOutput.BrowserConsole, false, 0)]
	[InlineData(TrackingOutput.Both, false, 1)]
	public async Task Without_both_outputs_in_WebAssembly_a_script_that_will_not_load_changes_nothing_in_the_log(
		TrackingOutput output,
		bool isBrowser,
		int expectedEntriesPerRender
	)
	{
		var outputs = new Outputs(output, isBrowser);
		outputs.Js.ImportFailure = new JSException("Failed to fetch dynamically imported module");
		outputs.Write(Render(1));
		await LoopEndedAsync(outputs.BrowserConsole);

		outputs.Write(Render(2));

		Assert.Equal(expectedEntriesPerRender, outputs.Logged().Count(entry => entry.RenderNumber == "2"));
	}

	[Fact]
	public async Task In_WebAssembly_with_both_outputs_nothing_is_logged_while_the_script_works_or_is_paused()
	{
		var outputs = new Outputs(TrackingOutput.Both, isBrowser: true);
		outputs.Write(Render(1));
		await outputs.Js.Module.WaitForBatchesAsync(1);
		outputs.Js.Module.FailNextCall(new OperationCanceledException("timed out"));
		outputs.Write(Render(2));
		await PausedAsync(outputs.Logs);

		outputs.Write(Render(3));

		var batches = await outputs.Js.Module.WaitForBatchesAsync(2);
		Assert.Equal(["Counter render #1", "Counter render #3"], batches.SelectMany(RendersIn).Select(e => e.Title));
		Assert.Empty(outputs.Logged());
	}

	/// <summary>The logger and browser console outputs side by side, each written to when it's on, as a session does it.</summary>
	private sealed class Outputs
	{
		private readonly IRenderEventSink[] _sinks;
		private readonly TrackingOptions _options;

		public Outputs(TrackingOutput output, bool isBrowser, bool hasJSRuntime = true)
		{
			var (loggerFactory, logs) = CollectedLogs.Create();
			var services = new ServiceCollection();
			if (hasJSRuntime)
				services.AddSingleton<IJSRuntime>(Js);
			Logs = logs;
			BrowserConsole = new(services.BuildServiceProvider(), loggerFactory);
			_sinks = [new LoggerSink(loggerFactory), BrowserConsole];
			_options = TrackingOptions.From(new WhyDidYouRenderConfig { Output = output }, isBrowser);
		}

		public FakeJSRuntime Js { get; } = new();

		public FakeLogCollector Logs { get; }

		public BrowserConsoleSink BrowserConsole { get; }

		public void Write(RenderEvent render)
		{
			foreach (var sink in _sinks.Where(s => s.IsEnabled(_options)))
				sink.Write(render, _session, _options);
		}

		public void WriteWarning(TrackingWarning warning)
		{
			foreach (var sink in _sinks.Where(s => s.IsEnabled(_options)))
				sink.WriteWarning(warning, _session, _options);
		}

		/// <summary>The renders and warnings in the log, without the library's own messages.</summary>
		public List<(int EventId, string? RenderNumber)> Logged() =>
			[
				.. Logs.GetSnapshot()
					.Where(r => r.Category == LogCategories.Renders)
					.Select(r => (r.Id.Id, r.GetStructuredStateValue("RenderNumber"))),
			];
	}

	private static IEnumerable<BrowserRenderMessage> RendersIn(BrowserBatch batch) =>
		batch.Entries.Select(e => e.Render).OfType<BrowserRenderMessage>();

	private static RenderEvent Render(int number) => Renders.Create() with { RenderNumber = number };

	private static (BrowserConsoleSink Sink, FakeJSRuntime Js, FakeLogCollector Logs) CreateSink(
		int capacity = 500,
		int maxBatch = 100,
		TimeSpan? callTimeout = null,
		ILoggerFactory? loggerFactory = null
	)
	{
		var js = new FakeJSRuntime();
		var (collectingFactory, logs) = CollectedLogs.Create();
		var services = new ServiceCollection().AddSingleton<IJSRuntime>(js).BuildServiceProvider();
		var sink = new BrowserConsoleSink(
			services,
			loggerFactory ?? collectingFactory,
			capacity,
			maxBatch,
			callTimeout ?? TimeSpan.FromSeconds(5)
		);
		return (sink, js, logs);
	}

	/// <summary>A scope that ends, disposing what it made, just as it's asked for a service.</summary>
	private sealed class EndingScope : IServiceProvider
	{
		public Action OnGetService { get; set; } = () => { };

		public bool WasAsked { get; private set; }

		public object? GetService(Type serviceType)
		{
			WasAsked = true;
			OnGetService();
			throw new ObjectDisposedException(nameof(IServiceProvider));
		}
	}

	private static Task LoopEndedAsync(BrowserConsoleSink sink) => sink.Loop.WaitAsync(_timeout);

	/// <summary>Polls, because the log collector can't say when an entry arrives. For the fakes, there's <see cref="Signal"/>.</summary>
	private static async Task PausedAsync(FakeLogCollector logs)
	{
		var deadline = DateTime.UtcNow + _timeout;
		while (!logs.GetSnapshot().Any(r => r.Id.Id == 1104))
		{
			Assert.True(DateTime.UtcNow < deadline, "The browser console never paused.");
			await Task.Delay(10);
		}
	}

	/// <summary>Wakes whoever waits for a condition each time something it can depend on has changed.</summary>
	private sealed class Signal
	{
		private TaskCompletionSource _next = Create();

		public void Raise() => Interlocked.Exchange(ref _next, Create()).SetResult();

		public async Task WaitUntilAsync(Func<bool> condition)
		{
			while (true)
			{
				// Before the condition, so a change right after it isn't missed.
				var next = Volatile.Read(ref _next).Task;
				if (condition())
					return;
				await next.WaitAsync(_timeout);
			}
		}

		private static TaskCompletionSource Create() => new(TaskCreationOptions.RunContinuationsAsynchronously);
	}

	/// <summary>An IJSRuntime that hands out one fake module and records the imports asked for.</summary>
	private sealed class FakeJSRuntime : IJSRuntime
	{
		private readonly ConcurrentQueue<string> _imports = new();
		private readonly Signal _imported = new();
		private Task _beforeImport = Task.CompletedTask;

		public FakeModule Module { get; } = new();

		public Exception? ImportFailure { get; set; }

		public IReadOnlyCollection<string> Imports => _imports;

		public Task WaitForImportAsync() => _imported.WaitUntilAsync(() => !_imports.IsEmpty);

		/// <summary>Holds the import until the gate is set, whatever its token says, as if its result was already on the way.</summary>
		public TaskCompletionSource HoldImport()
		{
			var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			_beforeImport = gate.Task;
			return gate;
		}

		public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
			InvokeAsync<TValue>(identifier, CancellationToken.None, args);

		public async ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args)
		{
			Assert.Equal("import", identifier);
			_imports.Enqueue((string)args![0]!);
			_imported.Raise();
			await _beforeImport;
			return ImportFailure is null ? (TValue)(object)Module : throw ImportFailure;
		}
	}

	/// <summary>The script, faked: records each logBatch call, and can hold, fail or hang the next one.</summary>
	private sealed class FakeModule : IJSObjectReference
	{
		private readonly ConcurrentQueue<BrowserBatch> _batches = new();
		private readonly ConcurrentQueue<Func<CancellationToken, Task>> _nextCalls = new();
		private readonly Signal _changed = new();
		private int _callsStarted;
		private int _disposals;

		public Exception? DisposeFailure { get; set; }

		public int CallsStarted => Volatile.Read(ref _callsStarted);

		public int Disposals => Volatile.Read(ref _disposals);

		public bool WasDisposed => Disposals > 0;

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
			_changed.Raise();
			if (_nextCalls.TryDequeue(out var before))
				await before(cancellationToken);
			_batches.Enqueue(JsonSerializer.Deserialize((string)args![0]!, BrowserConsoleJsonContext.Default.BrowserBatch)!);
			_changed.Raise();
			return default!;
		}

		public async Task<List<BrowserBatch>> WaitForBatchesAsync(int count)
		{
			await _changed.WaitUntilAsync(() => _batches.Count >= count);
			return [.. _batches];
		}

		public Task WaitForCallsStartedAsync(int count) => _changed.WaitUntilAsync(() => CallsStarted >= count);

		public Task WaitForDisposalAsync() => _changed.WaitUntilAsync(() => WasDisposed);

		public ValueTask DisposeAsync()
		{
			Interlocked.Increment(ref _disposals);
			_changed.Raise();
			return DisposeFailure is null ? ValueTask.CompletedTask : ValueTask.FromException(DisposeFailure);
		}
	}
}
