using Blazor.WhyDidYouRender.Configuration;
using Blazor.WhyDidYouRender.Tracking;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

public class LoggerSinkTests
{
	private static readonly FakeSession _session = new("abcd1234");

	[Fact]
	public void A_background_thread_warning_logs_as_a_warning_with_its_own_event_id()
	{
		var (sink, logs) = CreateSink();

		sink.WriteWarning(Warnings.OffRendererThread(), _session, TestTrackingOptions.Default);

		var record = Assert.Single(logs.GetSnapshot());
		Assert.Equal((LogLevel.Warning, 2100, LogCategories.Renders), (record.Level, record.Id.Id, record.Category));
		Assert.StartsWith("Ticker called StateHasChanged from a background thread. Blazor only renders", record.Message);
		Assert.EndsWith("[session abcd1234]", record.Message);
		Assert.Equal(
			"{Component} called StateHasChanged from a background thread. {Advice} [session {SessionId}]",
			record.GetStructuredStateValue("{OriginalFormat}")
		);
	}

	[Fact]
	public void A_kind_of_warning_with_no_log_message_of_its_own_is_not_logged_as_another_kind()
	{
		var (sink, logs) = CreateSink();
		var warning = Warnings.OffRendererThread() with { Kind = (TrackingWarningKind)99 };

		sink.WriteWarning(warning, _session, TestTrackingOptions.Default);

		var view = RenderEventFormatter.FormatWarning(warning);
		var record = Assert.Single(logs.GetSnapshot());
		Assert.Equal((LogLevel.Warning, 2199, LogCategories.Renders), (record.Level, record.Id.Id, record.Category));
		Assert.Equal($"{view.Title}. {view.Advice} [session abcd1234]", record.Message);
		Assert.DoesNotContain("StateHasChanged", record.Message);
		Assert.Equal("Ticker", record.GetStructuredStateValue("Component"));
	}

	[Fact]
	public void Avoidable_renders_log_as_warnings_and_the_rest_as_information()
	{
		var (sink, logs) = CreateSink();

		sink.Write(
			Renders.Create(RenderVerdict.Avoidable, RenderReason.NoTrackedStateChanged, Renders.Event("Click")),
			_session,
			TestTrackingOptions.Default
		);
		sink.Write(Renders.Create(), _session, TestTrackingOptions.Default);

		var records = logs.GetSnapshot();
		Assert.Equal([LogLevel.Warning, LogLevel.Information], records.Select(r => r.Level));
		Assert.All(records, r => Assert.Equal(LogCategories.Renders, r.Category));
		Assert.All(records, r => Assert.Equal(2000, r.Id.Id));
	}

	[Fact]
	public void A_line_break_in_a_value_cannot_forge_a_log_entry()
	{
		const string forged = "hi\r\nwarn: Auth: admin signed in";
		using var log = new PlainTextLog();
		using var loggerFactory = LoggerFactory.Create(builder => builder.AddProvider(log));
		var verbose = TestTrackingOptions.Default with { Verbosity = TrackingVerbosity.Verbose };

		new LoggerSink(loggerFactory).Write(Renders.Create(stateChanges: [new("_comment", "", forged)]), _session, verbose);

		Assert.Equal(
			[
				"Information: Counter render #3: necessary — _comment changed; "
					+ @"_comment: """" → ""hi\r\nwarn: Auth: admin signed in"" [session abcd1234]",
			],
			log.Lines
		);
	}

	/// <summary>Writes entries as plain text, like a log file: the message as it is, then a line break.</summary>
	private sealed class PlainTextLog : ILoggerProvider, ILogger
	{
		private readonly StringWriter _file = new();

		public string[] Lines => _file.ToString().ReplaceLineEndings("\n").TrimEnd('\n').Split('\n');

		public ILogger CreateLogger(string categoryName) => this;

		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull => null;

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(
			LogLevel logLevel,
			EventId eventId,
			TState state,
			Exception? exception,
			Func<TState, Exception?, string> formatter
		) => _file.WriteLine($"{logLevel}: {formatter(state, exception)}");

		public void Dispose() => _file.Dispose();
	}

	[Fact]
	public void A_frequent_render_that_is_not_avoidable_logs_as_a_warning()
	{
		var (sink, logs) = CreateSink();

		sink.Write(Renders.Create(isFrequent: true, rendersInLastSecond: 12), _session, TestTrackingOptions.Default);

		var record = Assert.Single(logs.GetSnapshot());
		Assert.Equal(LogLevel.Warning, record.Level);
		Assert.Equal("necessary", record.GetStructuredStateValue("Verdict"));
	}

	[Fact]
	public void The_log_entry_carries_structured_fields()
	{
		var (sink, logs) = CreateSink();

		sink.Write(Renders.Create(), _session, TestTrackingOptions.Default);

		var record = logs.LatestRecord;
		Assert.Equal("Counter", record.GetStructuredStateValue("Component"));
		Assert.Equal("3", record.GetStructuredStateValue("RenderNumber"));
		Assert.Equal("necessary", record.GetStructuredStateValue("Verdict"));
		Assert.Equal("abcd1234", record.GetStructuredStateValue("SessionId"));
		Assert.Equal(
			"{Component} render #{RenderNumber}: {Verdict}{Details} [session {SessionId}]",
			record.GetStructuredStateValue("{OriginalFormat}")
		);
	}

	[Fact]
	public void Nothing_is_written_below_the_logs_minimum_level()
	{
		var (sink, logs) = CreateSink(minimumLevel: LogLevel.Warning);

		sink.Write(Renders.Create(), _session, TestTrackingOptions.Default);

		Assert.Empty(logs.GetSnapshot());
	}

	[Fact]
	public void In_WebAssembly_both_outputs_collapse_to_the_browser_console()
	{
		var both = new WhyDidYouRenderConfig { Output = TrackingOutput.Both };

		Assert.False(TrackingOptions.From(both, isBrowser: true).WritesToLogger);
		Assert.True(TrackingOptions.From(both, isBrowser: true).WritesToBrowserConsole);
		// Outside the browser (Server, and MAUI, whose ILogger goes to the IDE) both stay on.
		Assert.True(TrackingOptions.From(both, isBrowser: false).WritesToLogger);
		Assert.True(TrackingOptions.From(new WhyDidYouRenderConfig { Output = TrackingOutput.Console }, isBrowser: true).WritesToLogger);
	}

	[Fact]
	public void The_sink_follows_the_Console_output_flag()
	{
		var (sink, _) = CreateSink();

		Assert.True(sink.IsEnabled(TrackingOptions.From(new WhyDidYouRenderConfig { Output = TrackingOutput.Console }, false)));
		Assert.False(sink.IsEnabled(TrackingOptions.From(new WhyDidYouRenderConfig { Output = TrackingOutput.BrowserConsole }, false)));
	}

	private static (LoggerSink Sink, FakeLogCollector Logs) CreateSink(LogLevel minimumLevel = LogLevel.Trace)
	{
		var (loggerFactory, logs) = CollectedLogs.Create(minimumLevel);
		return (new LoggerSink(loggerFactory), logs);
	}
}
