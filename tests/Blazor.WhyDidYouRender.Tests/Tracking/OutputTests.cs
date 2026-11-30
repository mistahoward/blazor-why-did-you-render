using Blazor.WhyDidYouRender.Configuration;
using Blazor.WhyDidYouRender.Tracking;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

/// <summary>Builds RenderEvents for output tests without rendering anything.</summary>
internal static class Renders
{
	public static RenderEvent Create(
		RenderVerdict verdict = RenderVerdict.Necessary,
		RenderReason reason = RenderReason.None,
		RenderTriggers? triggers = null,
		IReadOnlyList<FieldChange>? stateChanges = null,
		IReadOnlyList<string>? unobserved = null,
		TimeSpan? duration = null,
		bool isFrequent = false,
		int rendersInLastSecond = 1
	) =>
		new(
			typeof(Renders),
			"Counter",
			3,
			verdict,
			reason,
			triggers ?? RenderTriggers.None,
			stateChanges ?? [],
			true,
			unobserved ?? [],
			duration,
			rendersInLastSecond,
			isFrequent,
			null,
			DateTimeOffset.UtcNow
		);

	public static RenderTriggers Event(string name, int stateHasChangedCalls = 0) => new(false, [], [name], stateHasChangedCalls, false);
}

public class RenderEventFormatterTests
{
	private static readonly TrackingOptions _normal = new();

	[Fact]
	public void A_necessary_render_names_what_changed_and_what_asked_for_it()
	{
		var render = Renders.Create(
			triggers: Renders.Event("IncrementCount"),
			stateChanges: [new("_currentCount", 0, 1)],
			duration: TimeSpan.FromMilliseconds(0.42)
		);

		var view = RenderEventFormatter.Format(render, _normal);

		Assert.Equal("Counter render #3", view.Title);
		Assert.Equal("necessary", view.Verdict);
		Assert.Equal(RenderSeverity.Info, view.Severity);
		Assert.Equal(" — _currentCount changed [event: IncrementCount] (0.42 ms)", view.Details);
		var change = Assert.Single(view.Changes);
		Assert.Equal(("state", "_currentCount", "0", "1"), (change.Kind, change.Name, change.Previous, change.Current));
	}

	[Fact]
	public void Batched_StateHasChanged_calls_read_as_one_render()
	{
		var view = RenderEventFormatter.Format(Renders.Create(triggers: Renders.Event("Click", stateHasChangedCalls: 3)), _normal);

		Assert.Contains("3 StateHasChanged → 1 render", view.Triggers);
	}

	[Fact]
	public void An_avoidable_render_is_a_warning_with_a_tip()
	{
		var view = RenderEventFormatter.Format(
			Renders.Create(
				RenderVerdict.Avoidable,
				RenderReason.NoTrackedStateChanged,
				Renders.Event("DoNothing", stateHasChangedCalls: 1)
			),
			_normal
		);

		Assert.Equal(RenderSeverity.Warning, view.Severity);
		Assert.Equal("nothing it tracks changed since the last render", view.Headline);
		Assert.StartsWith("Only call StateHasChanged when something changed", view.Tip);
	}

	[Fact]
	public void A_parent_driven_avoidable_render_suggests_ShouldRender()
	{
		var triggers = new RenderTriggers(true, [new("Settings", 1, 1, ParameterChangeKind.EqualValue, false)], [], 0, false);

		var view = RenderEventFormatter.Format(
			Renders.Create(RenderVerdict.Avoidable, RenderReason.ParametersUnchanged, triggers),
			_normal
		);

		Assert.Equal("the parent re-rendered and passed the same values", view.Headline);
		Assert.Contains("override ShouldRender", view.Tip);
		Assert.Equal("new instance, equal value", Assert.Single(view.Changes).Note);
	}

	[Fact]
	public void Can_t_tell_names_the_fields_it_cannot_see_into()
	{
		var view = RenderEventFormatter.Format(
			Renders.Create(
				RenderVerdict.Undetermined,
				RenderReason.UnobservedState,
				Renders.Event("Save"),
				unobserved: ["_model", "_items"]
			),
			_normal
		);

		Assert.Equal("can't tell", view.Verdict);
		Assert.Equal("it can't see inside _model and _items", view.Headline);
		Assert.Contains("TrackCollectionContents", view.Tip);
	}

	[Fact]
	public void A_frequent_render_is_a_warning_and_says_how_frequent()
	{
		var view = RenderEventFormatter.Format(Renders.Create(isFrequent: true, rendersInLastSecond: 9), _normal);

		Assert.Equal(RenderSeverity.Warning, view.Severity);
		Assert.Equal("frequent: 9 renders in the last second", view.Frequency);
	}

	[Fact]
	public void Minimal_verbosity_is_the_verdict_alone_and_verbose_adds_the_values()
	{
		var render = Renders.Create(triggers: Renders.Event("Increment"), stateChanges: [new("_count", 0, 1)]);

		Assert.Equal("", RenderEventFormatter.Format(render, new TrackingOptions { Verbosity = TrackingVerbosity.Minimal }).Details);
		Assert.DoesNotContain("0 → 1", RenderEventFormatter.Format(render, _normal).Details);
		Assert.EndsWith(
			"; _count: 0 → 1",
			RenderEventFormatter.Format(render, new TrackingOptions { Verbosity = TrackingVerbosity.Verbose }).Details
		);
	}

	[Fact]
	public void Changes_past_the_limit_are_counted_not_listed()
	{
		var changes = Enumerable.Range(0, 5).Select(i => new FieldChange($"_f{i}", i, i + 1)).ToList();
		var options = new TrackingOptions { Verbosity = TrackingVerbosity.Verbose, MaxChangesListed = 2 };

		var view = RenderEventFormatter.Format(Renders.Create(stateChanges: changes), options);

		Assert.Equal(2, view.Changes.Count);
		Assert.Equal(3, view.ChangesNotListed);
		Assert.EndsWith(" and 3 more", view.Details);
	}

	[Theory]
	[InlineData(null, "null")]
	[InlineData("hi", "\"hi\"")]
	[InlineData(42, "42")]
	[InlineData(true, "true")]
	[InlineData(1.5, "1.5")]
	public void Simple_values_print_as_themselves(object? value, string expected) =>
		Assert.Equal(expected, RenderEventFormatter.FormatValue(value));

	[Fact]
	public void Collections_print_their_size_and_mutable_objects_their_type()
	{
		Assert.Equal("[2 items]", RenderEventFormatter.FormatValue(new CollectionSnapshot([1, 2], 2)));
		Assert.Equal("(List<String>)", RenderEventFormatter.FormatValue(new List<string>()));
	}

	[Fact]
	public void Immutable_records_print_their_contents_and_long_text_is_cut_short()
	{
		Assert.Equal("Point { X = 1, Y = 2 }", RenderEventFormatter.FormatValue(new Point(1, 2)));

		var formatted = RenderEventFormatter.FormatValue(new string('x', 200));
		Assert.Equal(80, formatted.Length);
		Assert.EndsWith("…", formatted);
	}

	private sealed record Point(int X, int Y);
}

public class LoggerSinkTests
{
	private static readonly FakeSession _session = new("abcd1234");

	[Fact]
	public void Avoidable_renders_log_as_warnings_and_the_rest_as_information()
	{
		var (sink, logs) = CreateSink();

		sink.Write(
			Renders.Create(RenderVerdict.Avoidable, RenderReason.NoTrackedStateChanged, Renders.Event("Click")),
			_session,
			new TrackingOptions()
		);
		sink.Write(Renders.Create(), _session, new TrackingOptions());

		var records = logs.GetSnapshot();
		Assert.Equal([LogLevel.Warning, LogLevel.Information], records.Select(r => r.Level));
		Assert.All(records, r => Assert.Equal(LogCategories.Renders, r.Category));
		Assert.All(records, r => Assert.Equal(2000, r.Id.Id));
	}

	[Fact]
	public void The_log_entry_carries_structured_fields()
	{
		var (sink, logs) = CreateSink();

		sink.Write(Renders.Create(), _session, new TrackingOptions());

		var record = logs.LatestRecord;
		Assert.Equal("Counter", record.GetStructuredStateValue("Component"));
		Assert.Equal("3", record.GetStructuredStateValue("RenderNumber"));
		Assert.Equal("necessary", record.GetStructuredStateValue("Verdict"));
		Assert.Equal("abcd1234", record.GetStructuredStateValue("SessionId"));
	}

	[Fact]
	public void Nothing_is_written_below_the_logs_minimum_level()
	{
		var (sink, logs) = CreateSink(minimumLevel: LogLevel.Warning);

		sink.Write(Renders.Create(), _session, new TrackingOptions());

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
		var logs = new FakeLogCollector();
		var factory = LoggerFactory.Create(builder => builder.SetMinimumLevel(minimumLevel).AddProvider(new FakeLoggerProvider(logs)));
		return (new LoggerSink(factory), logs);
	}
}

public class RenderTrackingSessionTests
{
	[Fact]
	public void A_failing_output_is_turned_off_and_reported_once_while_the_others_keep_working()
	{
		var failing = new RecordingSink("failing") { Throws = true };
		var working = new RecordingSink("working");
		var (session, logs) = CreateSession(failing, working);

		session.Publish(Renders.Create());
		session.Publish(Renders.Create());

		Assert.Equal(1, failing.Calls);
		Assert.Equal(2, working.Calls);
		var report = Assert.Single(logs.GetSnapshot(), r => r.Id.Id == 1101);
		Assert.Contains("failing output failed", report.Message);
	}

	[Fact]
	public void Outputs_the_options_turn_off_are_skipped()
	{
		var off = new RecordingSink("off") { Enabled = false };
		var (session, _) = CreateSession(off);

		session.Publish(Renders.Create());

		Assert.Equal(0, off.Calls);
	}

	[Fact]
	public void A_disposed_session_drops_events()
	{
		var sink = new RecordingSink("sink");
		var (session, _) = CreateSession(sink);

		session.Dispose();
		session.Publish(Renders.Create());

		Assert.Equal(0, sink.Calls);
	}

	[Fact]
	public void A_tracking_failure_is_logged_with_the_component_name()
	{
		var (session, logs) = CreateSession();

		session.ReportFailure(TrackingFailure.State, typeof(List<int>), new InvalidOperationException("boom"));

		var record = Assert.Single(logs.GetSnapshot(), r => r.Id.Id == 1100);
		Assert.Equal(LogLevel.Warning, record.Level);
		Assert.Contains("List<Int32>", record.Message);
		Assert.IsType<InvalidOperationException>(record.Exception);
	}

	[Fact]
	public void Starting_a_session_logs_its_id_at_debug_level()
	{
		var (session, logs) = CreateSession();

		var started = Assert.Single(logs.GetSnapshot(), r => r.Id.Id == 1000);
		Assert.Equal(LogLevel.Debug, started.Level);
		Assert.Contains(session.Id, started.Message);
	}

	private static (RenderTrackingSession Session, FakeLogCollector Logs) CreateSession(params RecordingSink[] sinks)
	{
		var logs = new FakeLogCollector();
		var loggerFactory = LoggerFactory.Create(builder =>
			builder.SetMinimumLevel(LogLevel.Trace).AddProvider(new FakeLoggerProvider(logs))
		);
		var services = new ServiceCollection();
		foreach (var sink in sinks)
			services.AddSingleton<IRenderEventSink>(sink);
		var holder = new WhyDidYouRenderOptionsHolder(new TestOptionsMonitor(new WhyDidYouRenderConfig()), loggerFactory);
		return (new RenderTrackingSession(holder, services.BuildServiceProvider(), loggerFactory), logs);
	}

	private sealed class RecordingSink(string name) : IRenderEventSink
	{
		public int Calls { get; private set; }

		public bool Throws { get; init; }

		public bool Enabled { get; init; } = true;

		public string Name => name;

		public bool IsEnabled(TrackingOptions options) => Enabled;

		public void Write(RenderEvent renderEvent, IRenderTrackingSession session, TrackingOptions options)
		{
			Calls++;
			if (Throws)
				throw new InvalidOperationException("output down");
		}
	}
}

/// <summary>A session that only has an id, for sinks under test.</summary>
internal sealed record FakeSession(string Id) : IRenderTrackingSession;
