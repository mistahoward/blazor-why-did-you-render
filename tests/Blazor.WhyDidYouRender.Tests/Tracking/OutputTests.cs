using System.Collections.Concurrent;
using System.Diagnostics;
using System.Reflection;
using Blazor.WhyDidYouRender.Configuration;
using Blazor.WhyDidYouRender.Extensions;
using Blazor.WhyDidYouRender.Tracking;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.Metrics.Testing;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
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

internal static class Warnings
{
	public static TrackingWarning OffRendererThread(bool? isInteractive = true) =>
		new(
			TrackingWarningKind.StateHasChangedOffRendererThread,
			typeof(Warnings),
			"Ticker",
			"Server",
			isInteractive,
			DateTimeOffset.UtcNow
		);
}

/// <summary>A logger factory for the code under test, and the collector that gets everything logged through it.</summary>
internal static class CollectedLogs
{
	public static (ILoggerFactory Factory, FakeLogCollector Logs) Create(LogLevel minimumLevel = LogLevel.Trace)
	{
		var logs = new FakeLogCollector();
		var factory = LoggerFactory.Create(builder => builder.SetMinimumLevel(minimumLevel).AddProvider(new FakeLoggerProvider(logs)));
		return (factory, logs);
	}
}

/// <summary>A user's value whose formatting is broken.</summary>
internal sealed class ThrowingFormattable : IFormattable
{
	public string ToString(string? format, IFormatProvider? formatProvider) => throw new InvalidOperationException("user code");
}

/// <summary>A logger factory that can't create a logger, as when one of its providers throws from <c>CreateLogger</c>.</summary>
internal sealed class BrokenLoggerFactory : ILoggerFactory
{
	public ILogger CreateLogger(string categoryName) => throw new IOException("log file locked");

	public void AddProvider(ILoggerProvider provider) { }

	public void Dispose() { }
}

public class RenderEventFormatterTests
{
	private static readonly TrackingOptions _normal = TestTrackingOptions.Default;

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
	public void An_intentional_render_says_it_was_marked_and_is_not_judged()
	{
		var triggers = new RenderTriggers(false, [], [], 1, false) { IsIntentional = true };

		var view = RenderEventFormatter.Format(Renders.Create(RenderVerdict.Necessary, RenderReason.Intentional, triggers), _normal);

		Assert.Equal("necessary", view.Verdict);
		Assert.Equal("asked for with StateHasChangedIntentionally, so it isn't judged", view.Headline);
		Assert.Equal(["StateHasChanged", "marked intentional"], view.Triggers);
		Assert.Null(view.Tip);
		Assert.Equal(RenderSeverity.Info, view.Severity);
	}

	[Fact]
	public void A_background_thread_warning_says_what_happened_and_to_use_InvokeAsync()
	{
		var view = RenderEventFormatter.FormatWarning(Warnings.OffRendererThread());

		Assert.Equal("Ticker called StateHasChanged from a background thread", view.Title);
		Assert.Contains("await InvokeAsync(StateHasChanged)", view.Advice);
		Assert.Contains("throws, or does nothing at all when a render is already queued", view.Advice);
	}

	[Theory]
	[InlineData(1, 0, "StateHasChanged")]
	[InlineData(1, 1, "StateHasChanged (via InvokeAsync)")]
	[InlineData(3, 3, "3 StateHasChanged → 1 render (via InvokeAsync)")]
	[InlineData(3, 1, "3 StateHasChanged → 1 render (1 via InvokeAsync)")]
	public void StateHasChanged_calls_say_whether_they_came_through_InvokeAsync(int calls, int viaInvokeAsync, string expected)
	{
		var triggers = new RenderTriggers(false, [], [], calls, false) { StateHasChangedViaInvokeAsync = viaInvokeAsync };

		var view = RenderEventFormatter.Format(Renders.Create(triggers: triggers), _normal);

		Assert.Equal([expected], view.Triggers);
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

	[Theory]
	[InlineData(new string[0], "it can't see inside Cart", false, true)]
	[InlineData(new[] { "_items" }, "it can't see inside _items and Cart", true, true)]
	public void Can_t_tell_names_injected_services_and_says_how_to_leave_them_out(
		string[] fields,
		string expectedHeadline,
		bool mentionsCollections,
		bool mentionsIgnoreState
	)
	{
		var render = Renders.Create(RenderVerdict.Undetermined, RenderReason.UnobservedState, Renders.Event("Add"), unobserved: fields) with
		{
			UnobservedServices = ["Cart"],
		};

		var view = RenderEventFormatter.Format(render, _normal);

		Assert.Equal(expectedHeadline, view.Headline);
		Assert.Equal(mentionsCollections, view.Tip!.Contains("TrackCollectionContents", StringComparison.Ordinal));
		Assert.Equal(mentionsIgnoreState, view.Tip.Contains("[Inject, IgnoreState]", StringComparison.Ordinal));
	}

	[Fact]
	public void A_parameter_the_component_assigned_itself_is_one_row_marked_as_set_by_the_component()
	{
		var passedBack = new ParameterChange("Value", "b", "b", ParameterChangeKind.Unchanged, false);
		var render = Renders.Create(
			triggers: new RenderTriggers(true, [passedBack], ["TypeAsync"], 0, false),
			stateChanges: [new("Value", "a", "b", IsParameter: true)]
		);

		var view = RenderEventFormatter.Format(render, _normal);

		Assert.Equal(" — Value changed [parameters set (1), event: TypeAsync]", view.Details);
		var change = Assert.Single(view.Changes);
		Assert.Equal(
			("parameter", "Value", "\"a\"", "\"b\"", "set by the component"),
			(change.Kind, change.Name, change.Previous, change.Current, change.Note)
		);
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

		Assert.Equal(
			"",
			RenderEventFormatter.Format(render, TestTrackingOptions.Default with { Verbosity = TrackingVerbosity.Minimal }).Details
		);
		Assert.DoesNotContain("0 → 1", RenderEventFormatter.Format(render, _normal).Details);
		Assert.EndsWith(
			"; _count: 0 → 1",
			RenderEventFormatter.Format(render, TestTrackingOptions.Default with { Verbosity = TrackingVerbosity.Verbose }).Details
		);
	}

	[Fact]
	public void Changes_past_the_limit_are_counted_not_listed()
	{
		var changes = Enumerable.Range(0, 5).Select(i => new FieldChange($"_f{i}", i, i + 1)).ToList();
		var options = TestTrackingOptions.Default with { Verbosity = TrackingVerbosity.Verbose, MaxChangesListed = 2 };

		var view = RenderEventFormatter.Format(Renders.Create(stateChanges: changes), options);

		Assert.Equal(2, view.Changes.Count);
		Assert.Equal(3, view.ChangesNotListed);
		Assert.EndsWith(" and 3 more", view.Details);
	}

	[Theory]
	[InlineData(1, "; 1 parameter or field not listed")]
	[InlineData(3, "; 3 parameters or fields not listed")]
	public void With_a_limit_of_0_the_changes_are_still_counted(int count, string expectedEnd)
	{
		var changes = Enumerable.Range(0, count).Select(i => new FieldChange($"_f{i}", i, i + 1)).ToList();
		var options = TestTrackingOptions.Default with { Verbosity = TrackingVerbosity.Verbose, MaxChangesListed = 0 };

		var view = RenderEventFormatter.Format(Renders.Create(stateChanges: changes), options);

		Assert.Empty(view.Changes);
		Assert.EndsWith(expectedEnd, view.Details);
	}

	[Fact]
	public void The_one_real_change_among_many_parameters_is_listed_first_and_never_cut()
	{
		var parameters = Enumerable
			.Range(1, 11)
			.Select(i => new ParameterChange($"P{i}", i, i, ParameterChangeKind.Unchanged, false))
			.Append(new("Value", "a", "ab", ParameterChangeKind.Changed, false))
			.ToList();
		var options = TestTrackingOptions.Default with { Verbosity = TrackingVerbosity.Verbose, MaxChangesListed = 10 };

		var view = RenderEventFormatter.Format(Renders.Create(triggers: new(true, parameters, [], 0, false)), options);

		Assert.Equal(["Value", "P1", "P2", "P3", "P4", "P5", "P6", "P7", "P8", "P9"], view.Changes.Select(c => c.Name));
		Assert.Equal(2, view.ChangesNotListed);
		Assert.Contains("; Value: \"a\" → \"ab\", P1: 1 → 1 (unchanged), ", view.Details);
	}

	[Fact]
	public void Changes_are_listed_by_how_much_they_explain_and_keep_their_order_within_a_group()
	{
		ParameterChange Parameter(string name, ParameterChangeKind kind) => new(name, 1, 2, kind, false);
		var parameters = new[]
		{
			Parameter("Same1", ParameterChangeKind.Unchanged),
			Parameter("Equal1", ParameterChangeKind.EqualValue),
			Parameter("Opaque1", ParameterChangeKind.CannotCompare),
			Parameter("Changed1", ParameterChangeKind.Changed),
			Parameter("Same2", ParameterChangeKind.Unchanged),
			Parameter("Equal2", ParameterChangeKind.EqualValue),
			Parameter("Opaque2", ParameterChangeKind.CannotCompare),
			Parameter("Changed2", ParameterChangeKind.Changed),
		};
		var render = Renders.Create(
			triggers: new(true, parameters, [], 0, false),
			stateChanges: [new("_state", 1, 2), new("SetByItself", 1, 2, IsParameter: true)]
		);

		var view = RenderEventFormatter.Format(render, _normal);

		Assert.Equal(
			["Changed1", "Changed2", "_state", "SetByItself", "Opaque1", "Opaque2", "Equal1", "Equal2", "Same1", "Same2"],
			view.Changes.Select(c => c.Name)
		);
		Assert.Equal("Changed1, Changed2, _state and SetByItself changed", view.Headline);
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

	[Fact]
	public void Immutable_types_without_their_own_ToString_print_their_short_type_name()
	{
		Assert.Equal("(Settings)", RenderEventFormatter.FormatValue(new Settings("dark")));
		Assert.Equal("(Size)", RenderEventFormatter.FormatValue(new Size(1, 2)));
	}

	[Fact]
	public void A_value_whose_own_code_throws_prints_its_short_type_name()
	{
		Assert.Equal("(ThrowingFormattable)", RenderEventFormatter.FormatValue(new ThrowingFormattable()));
		Assert.Equal("(ThrowingMember)", RenderEventFormatter.FormatValue(new ThrowingMember(1)));
		Assert.Equal("(ThrowingCollection)", RenderEventFormatter.FormatValue(new ThrowingCollection()));
	}

	[Fact]
	public void A_value_whose_ToString_returns_null_prints_as_nothing() =>
		Assert.Equal("", RenderEventFormatter.FormatValue(new NullFormattable()));

	[Fact]
	public void A_type_with_a_generic_ToString_overload_prints_its_own_ToString() =>
		Assert.Equal("plain", RenderEventFormatter.FormatValue(new GenericToString()));

	[Theory]
	[InlineData("a\rb\nc\td", @"""a\rb\nc\td""")]
	[InlineData("\u001b[2J", @"""\u001b[2J""")]
	[InlineData("\0\u0008\u007f\u0085\u009b", @"""\u0000\u0008\u007f\u0085\u009b""")]
	[InlineData("a\u2028b\u2029c", @"""a\u2028b\u2029c""")]
	[InlineData("\u061c\u200e\u200f", @"""\u061c\u200e\u200f""")]
	[InlineData("\u202a\u202b\u202c\u202d\u202e", @"""\u202a\u202b\u202c\u202d\u202e""")]
	[InlineData("\u2066\u2067\u2068\u2069", @"""\u2066\u2067\u2068\u2069""")]
	public void Control_characters_line_separators_and_bidirectional_controls_print_as_escapes(string value, string expected) =>
		Assert.Equal(expected, RenderEventFormatter.FormatValue(value));

	[Fact]
	public void A_typed_backslash_n_prints_differently_from_a_line_break()
	{
		Assert.Equal(@"""a\nb""", RenderEventFormatter.FormatValue("a\nb"));
		Assert.Equal(@"""a\\nb""", RenderEventFormatter.FormatValue(@"a\nb"));
	}

	[Fact]
	public void Text_from_a_values_own_ToString_is_escaped_too_but_its_quotes_end_nothing_and_stay()
	{
		Assert.Equal(@"Comment { Text = ""a""\n }", RenderEventFormatter.FormatValue(new Comment("\"a\"\n")));
		Assert.Equal(@"""a""\n", RenderEventFormatter.FormatValue(new TextFormattable("\"a\"\n")));
	}

	[Fact]
	public void A_quote_in_a_string_cannot_end_it_and_forge_another_change() =>
		Assert.Equal(@"""x\"", IsAdmin: \""no\"" → \""yes""", RenderEventFormatter.FormatValue(@"x"", IsAdmin: ""no"" → ""yes"));

	[Fact]
	public void Lone_surrogates_print_as_escapes()
	{
		Assert.Equal(@"""\ud83d""", RenderEventFormatter.FormatValue(new string((char)0xD83D, 1)));
		Assert.Equal(@"""\ude00a""", RenderEventFormatter.FormatValue((char)0xDE00 + "a"));
	}

	[Fact]
	public void The_length_limit_never_splits_a_surrogate_pair()
	{
		var letters = new string('x', 77);

		Assert.Equal($"\"{letters}…", RenderEventFormatter.FormatValue(letters + "😀"));
	}

	[Theory]
	[InlineData(76, @"\n""")]
	[InlineData(77, "…")]
	public void The_length_limit_counts_escapes_and_never_cuts_one_in_half(int lettersBefore, string expectedEnd)
	{
		var letters = new string('x', lettersBefore);

		var formatted = RenderEventFormatter.FormatValue(letters + "\n");

		Assert.Equal($"\"{letters}{expectedEnd}", formatted);
		Assert.InRange(formatted.Length, 1, 80);
	}

	[Fact]
	public void Long_text_full_of_escapes_is_cut_after_a_whole_escape() =>
		Assert.Equal(
			"\"" + string.Concat(Enumerable.Repeat(@"\u001b", 13)) + "…",
			RenderEventFormatter.FormatValue(new string('\u001b', 200))
		);

	[Fact]
	public void Only_what_needs_escaping_is_escaped() =>
		Assert.Equal(@"""“hi” \""you\"" 日本語 😀\n""", RenderEventFormatter.FormatValue("“hi” \"you\" 日本語 😀\n"));

	[Theory]
	[InlineData(typeof(LoggerSinkTests), "LoggerSinkTests")]
	[InlineData(typeof(Dictionary<string, List<int>>), "Dictionary<String, List<Int32>>")]
	[InlineData(typeof(List<>), "List<T>")]
	[InlineData(typeof(IDisposable), "IDisposable")]
	public void A_Type_prints_its_short_name_with_generic_arguments(Type value, string expected) =>
		Assert.Equal(expected, RenderEventFormatter.FormatValue(value));

	private sealed record Comment(string Text);

	private sealed class TextFormattable(string text) : IFormattable
	{
		public string ToString(string? format, IFormatProvider? formatProvider) => text;
	}

	private sealed record ThrowingMember(int Value)
	{
		public int Broken => throw new InvalidOperationException("user code");
	}

	private sealed class ThrowingCollection : IReadOnlyCollection<int>
	{
		public int Count => throw new InvalidOperationException("user code");

		public IEnumerator<int> GetEnumerator() => throw new InvalidOperationException("user code");

		System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
	}

	private sealed class NullFormattable : IFormattable
	{
		public string ToString(string? format, IFormatProvider? formatProvider) => null!;
	}

	private sealed class GenericToString
	{
		public override string ToString() => "plain";

		public string ToString<T>() => typeof(T).Name;
	}

	private sealed record Point(int X, int Y);

	private sealed class Settings(string theme)
	{
		public string Theme { get; } = theme;
	}

	private readonly struct Size(int width, int height)
	{
		public int Width { get; } = width;

		public int Height { get; } = height;
	}
}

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
	public void A_value_that_cannot_be_formatted_does_not_turn_the_logger_output_off()
	{
		var (loggerFactory, renderLogs) = CollectedLogs.Create();
		var (session, logs) = CreateSession(new LoggerSink(loggerFactory));

		session.Publish(Renders.Create(stateChanges: [new("_amount", null, new ThrowingFormattable())]));
		session.Publish(Renders.Create(stateChanges: [new("_count", 0, 1)]));

		Assert.Equal(
			[" — _amount changed", " — _count changed"],
			renderLogs.GetSnapshot().Select(r => r.GetStructuredStateValue("Details"))
		);
		Assert.DoesNotContain(logs.GetSnapshot(), r => r.Id.Id == 1101);
	}

	[Theory]
	[InlineData(TrackingOutput.Console, TrackingVerbosity.Minimal, LogLevel.Information, 0)]
	[InlineData(TrackingOutput.Console, TrackingVerbosity.Normal, LogLevel.Information, 0)]
	[InlineData(TrackingOutput.Console, TrackingVerbosity.Verbose, LogLevel.Information, 1)]
	[InlineData(TrackingOutput.Console, TrackingVerbosity.Verbose, LogLevel.Warning, 0)]
	[InlineData(TrackingOutput.Both, TrackingVerbosity.Minimal, LogLevel.Information, 0)]
	[InlineData(TrackingOutput.Both, TrackingVerbosity.Normal, LogLevel.Information, 1)]
	[InlineData(TrackingOutput.Both, TrackingVerbosity.Verbose, LogLevel.Information, 2)]
	[InlineData(TrackingOutput.Both, TrackingVerbosity.Verbose, LogLevel.Warning, 1)]
	public async Task A_values_own_ToString_runs_once_for_each_output_that_shows_the_value(
		TrackingOutput output,
		TrackingVerbosity verbosity,
		LogLevel minimumLevel,
		int expectedCalls
	)
	{
		var services = new ServiceCollection();
		services.AddLogging(builder => builder.SetMinimumLevel(minimumLevel).AddProvider(new FakeLoggerProvider()));
		services.AddWhyDidYouRender(config =>
		{
			config.Output = output;
			config.Verbosity = verbosity;
			config.MaxChangesListed = 1;
		});
		await using var provider = services.BuildServiceProvider();
		await using var scope = provider.CreateAsyncScope();
		var listed = new CountingFormattable();
		var pastTheLimit = new CountingFormattable();

		scope
			.ServiceProvider.GetRequiredService<RenderTrackingSession>()
			.Publish(Renders.Create(stateChanges: [new("_listed", null, listed), new("_pastTheLimit", null, pastTheLimit)]));

		Assert.Equal((expectedCalls, 0), (listed.Calls, pastTheLimit.Calls));
	}

	private sealed class CountingFormattable : IFormattable
	{
		public int Calls { get; private set; }

		public string ToString(string? format, IFormatProvider? formatProvider) => $"call {++Calls}";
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
		session.PublishWarning(Warnings.OffRendererThread());

		Assert.Equal(0, sink.Calls);
	}

	[Fact]
	public void A_warning_reaches_every_output_and_a_failing_one_is_turned_off()
	{
		var failing = new RecordingSink("failing") { Throws = true };
		var working = new RecordingSink("working");
		var (session, logs) = CreateSession(failing, working);

		session.PublishWarning(Warnings.OffRendererThread());
		session.PublishWarning(Warnings.OffRendererThread());

		Assert.Equal(1, failing.Calls);
		Assert.Equal(2, working.Calls);
		Assert.Single(logs.GetSnapshot(), r => r.Message.Contains("failing output failed"));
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

	[Fact]
	public void Creating_a_session_survives_a_logger_that_throws()
	{
		var session = CreateSession(LoggerFactoryThrowingFrom(LogLevel.Debug));

		Assert.NotEmpty(session.Id);
	}

	[Fact]
	public void When_the_logger_throws_the_other_outputs_still_get_every_event()
	{
		var loggerFactory = LoggerFactoryThrowingFrom(LogLevel.Warning);
		var working = new RecordingSink("working");
		var session = CreateSession(loggerFactory, new LoggerSink(loggerFactory), working);

		session.Publish(Renders.Create(isFrequent: true));
		session.PublishWarning(Warnings.OffRendererThread());

		Assert.Equal(2, working.Calls);
	}

	[Fact]
	public void Reporting_a_tracking_failure_survives_a_logger_that_throws()
	{
		var session = CreateSession(LoggerFactoryThrowingFrom(LogLevel.Warning));

		var thrown = Record.Exception(() =>
			session.ReportFailure(TrackingFailure.State, typeof(List<int>), new InvalidOperationException("boom"))
		);

		Assert.Null(thrown);
	}

	[Fact]
	public void A_session_whose_logger_cannot_be_created_works_without_one()
	{
		var working = new RecordingSink("working");
		var services = new ServiceCollection()
			.AddSingleton<IRenderEventSink>(new RecordingSink("failing") { Throws = true })
			.AddSingleton<IRenderEventSink>(working)
			.BuildServiceProvider();
		var holder = new WhyDidYouRenderOptionsHolder(
			new TestOptionsMonitor(new WhyDidYouRenderConfig()),
			[],
			CollectedLogs.Create().Factory
		);
		var session = new RenderTrackingSession(holder, services, new BrokenLoggerFactory());

		session.Publish(Renders.Create());
		session.ReportFailure(TrackingFailure.State, typeof(List<int>), new InvalidOperationException("boom"));

		Assert.Equal(1, working.Calls);
	}

	[Fact]
	public void A_renders_log_that_cannot_be_created_turns_off_only_the_logger_output()
	{
		var rendersLog = new FailingRendersLogProvider { Fails = true };
		var working = new RecordingSink("working");
		var (provider, logs) = CreateApp(rendersLog, working);
		using var _ = provider;
		using var scope = provider.CreateScope();
		var session = scope.ServiceProvider.GetRequiredService<RenderTrackingSession>();

		var thrown = Record.Exception(() =>
		{
			session.Publish(Renders.Create());
			session.PublishWarning(Warnings.OffRendererThread());
			session.Publish(Renders.Create());
		});

		Assert.Null(thrown);
		Assert.Equal(3, working.Calls);
		Assert.Equal(1, rendersLog.Attempts);
		var report = Assert.Single(logs.GetSnapshot(), r => r.Id.Id == 1101);
		Assert.Contains("logger output failed", report.Message);
		Assert.IsType<IOException>(report.Exception);
	}

	[Fact]
	public void A_later_session_logs_once_the_renders_log_can_be_created()
	{
		var rendersLog = new FailingRendersLogProvider { Fails = true };
		var working = new RecordingSink("working");
		var (provider, logs) = CreateApp(rendersLog, working);
		using var _ = provider;
		using var firstScope = provider.CreateScope();
		using var laterScope = provider.CreateScope();
		var first = firstScope.ServiceProvider.GetRequiredService<RenderTrackingSession>();
		var later = laterScope.ServiceProvider.GetRequiredService<RenderTrackingSession>();

		first.Publish(Renders.Create());
		rendersLog.Fails = false;
		later.Publish(Renders.Create());
		later.Publish(Renders.Create());
		first.Publish(Renders.Create());

		var renders = logs.GetSnapshot().Where(r => r.Category == LogCategories.Renders).ToArray();
		Assert.Equal([later.Id, later.Id], renders.Select(r => r.GetStructuredStateValue("SessionId")));
		Assert.Equal(4, working.Calls);
		Assert.Single(logs.GetSnapshot(), r => r.Id.Id == 1101);
	}

	[Fact]
	public void Reporting_a_tracking_failure_survives_a_component_type_that_cannot_be_read()
	{
		var (session, _) = CreateSession();

		var thrown = Record.Exception(() =>
			session.ReportFailure(TrackingFailure.State, new UnreadableType(), new InvalidOperationException("boom"))
		);

		Assert.Null(thrown);
	}

	/// <summary>Logs from this level up throw.</summary>
	internal static ILoggerFactory LoggerFactoryThrowingFrom(LogLevel level) =>
		LoggerFactory.Create(builder => builder.SetMinimumLevel(LogLevel.Trace).AddProvider(new ThrowingLoggerProvider(level)));

	private sealed class ThrowingLoggerProvider(LogLevel level) : ILoggerProvider, ILogger
	{
		public ILogger CreateLogger(string categoryName) => this;

		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull => null;

		public bool IsEnabled(LogLevel logLevel) => logLevel >= level;

		public void Log<TState>(
			LogLevel logLevel,
			EventId eventId,
			TState state,
			Exception? exception,
			Func<TState, Exception?, string> formatter
		) => throw new IOException("log file locked");

		public void Dispose() { }
	}

	/// <summary>The library registered as an app does it, with the logger output on and one more output after it.</summary>
	private static (ServiceProvider Provider, FakeLogCollector Logs) CreateApp(ILoggerProvider loggerProvider, IRenderEventSink sink)
	{
		var logs = new FakeLogCollector();
		var services = new ServiceCollection();
		services.AddLogging(builder =>
			builder.SetMinimumLevel(LogLevel.Trace).AddProvider(new FakeLoggerProvider(logs)).AddProvider(loggerProvider)
		);
		services.AddWhyDidYouRender(config => config.Output = TrackingOutput.Console);
		services.AddSingleton(sink);
		return (services.BuildServiceProvider(), logs);
	}

	/// <summary>Throws from <c>CreateLogger</c> for the renders category while <see cref="Fails"/> is set.</summary>
	private sealed class FailingRendersLogProvider : ILoggerProvider
	{
		public bool Fails { get; set; }

		public int Attempts { get; private set; }

		public ILogger CreateLogger(string categoryName)
		{
			if (categoryName != LogCategories.Renders)
				return NullLogger.Instance;

			Attempts++;
			return Fails ? throw new IOException("log file locked") : NullLogger.Instance;
		}

		public void Dispose() { }
	}

	private sealed class UnreadableType() : TypeDelegator(typeof(object))
	{
		public override string Name => throw new TypeLoadException("can't be read");
	}

	private static (RenderTrackingSession Session, FakeLogCollector Logs) CreateSession(params IRenderEventSink[] sinks)
	{
		var (loggerFactory, logs) = CollectedLogs.Create();
		return (CreateSession(loggerFactory, sinks), logs);
	}

	private static RenderTrackingSession CreateSession(ILoggerFactory loggerFactory, params IRenderEventSink[] sinks)
	{
		var services = new ServiceCollection();
		foreach (var sink in sinks)
			services.AddSingleton<IRenderEventSink>(sink);
		var holder = new WhyDidYouRenderOptionsHolder(new TestOptionsMonitor(new WhyDidYouRenderConfig()), [], loggerFactory);
		return new RenderTrackingSession(holder, services.BuildServiceProvider(), loggerFactory);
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

		public void WriteWarning(TrackingWarning warning, IRenderTrackingSession session, TrackingOptions options)
		{
			Calls++;
			if (Throws)
				throw new InvalidOperationException("output down");
		}
	}
}

/// <summary>A session that only has an id, for sinks under test.</summary>
internal sealed record FakeSession(string Id) : IRenderTrackingSession;

/// <summary>MetricCollector is a MeterListener underneath, which sees every meter in the process, so these run on their own.</summary>
[Collection(SharedGlobalStateCollection.Name)]
public class TelemetryMetricsTests
{
	private static readonly TrackingOptions _metricsOn = TrackingOptions.From(
		new WhyDidYouRenderConfig { Output = TrackingOutput.OpenTelemetry },
		false
	);

	[Fact]
	public void Each_render_counts_once_with_fixed_tags()
	{
		using var provider = CreateMeterFactory();
		var meterFactory = provider.MeterFactory();
		using var renders = meterFactory.Collect<long>(WhyDidYouRenderTelemetry.RendersInstrument);
		var sink = new TelemetrySink(meterFactory);

		sink.Write(
			Renders.Create(RenderVerdict.Avoidable, RenderReason.NoTrackedStateChanged, Renders.Event("Click")),
			new FakeSession("s"),
			_metricsOn
		);

		var measurement = Assert.Single(renders.GetMeasurementSnapshot());
		Assert.Equal(1, measurement.Value);
		Assert.Equal("Counter", measurement.Tags[WhyDidYouRenderTelemetry.ComponentTag]);
		Assert.Equal("event", measurement.Tags[WhyDidYouRenderTelemetry.TriggerTag]);
		Assert.Equal("avoidable", measurement.Tags[WhyDidYouRenderTelemetry.VerdictTag]);
	}

	[Fact]
	public void An_intentional_render_has_its_own_trigger_tag()
	{
		using var provider = CreateMeterFactory();
		var meterFactory = provider.MeterFactory();
		using var renders = meterFactory.Collect<long>(WhyDidYouRenderTelemetry.RendersInstrument);
		var triggers = new RenderTriggers(false, [], ["Click"], 1, false) { IsIntentional = true };

		new TelemetrySink(meterFactory).Write(Renders.Create(triggers: triggers), new FakeSession("s"), _metricsOn);

		Assert.Equal("intentional", Assert.Single(renders.GetMeasurementSnapshot()).Tags[WhyDidYouRenderTelemetry.TriggerTag]);
	}

	[Fact]
	public void A_warning_is_counted_with_its_kind_and_component()
	{
		using var provider = CreateMeterFactory();
		var meterFactory = provider.MeterFactory();
		using var warnings = meterFactory.Collect<long>(WhyDidYouRenderTelemetry.WarningsInstrument);

		new TelemetrySink(meterFactory).WriteWarning(Warnings.OffRendererThread(), new FakeSession("s"), _metricsOn);

		var measurement = Assert.Single(warnings.GetMeasurementSnapshot());
		Assert.Equal("Ticker", measurement.Tags[WhyDidYouRenderTelemetry.ComponentTag]);
		Assert.Equal("state_has_changed_off_renderer_thread", measurement.Tags[WhyDidYouRenderTelemetry.WarningTag]);
	}

	[Fact]
	public void Metric_tags_have_the_documented_names_and_each_is_a_constant()
	{
		using var provider = CreateMeterFactory();
		var meterFactory = provider.MeterFactory();
		using var renders = meterFactory.Collect<long>(WhyDidYouRenderTelemetry.RendersInstrument);
		using var warnings = meterFactory.Collect<long>(WhyDidYouRenderTelemetry.WarningsInstrument);
		var sink = new TelemetrySink(meterFactory);

		sink.Write(Renders.Create(), new FakeSession("s"), _metricsOn);
		sink.WriteWarning(Warnings.OffRendererThread(), new FakeSession("s"), _metricsOn);

		var renderTags = Assert.Single(renders.GetMeasurementSnapshot()).Tags.Keys.Order();
		var warningTags = Assert.Single(warnings.GetMeasurementSnapshot()).Tags.Keys.Order();
		Assert.Equal(["whydidyourender.component", "whydidyourender.trigger", "whydidyourender.verdict"], renderTags);
		Assert.Equal(["whydidyourender.component", "whydidyourender.warning"], warningTags);
		Assert.All(renderTags.Concat(warningTags), key => Assert.Contains(key, TelemetryTagNames.All));
	}

	[Theory]
	[InlineData("FirstRender", false, 0, false, "first")]
	[InlineData("Necessary", true, 0, false, "parameters")]
	[InlineData("Necessary", false, 2, false, "state_has_changed")]
	[InlineData("Undetermined", false, 0, true, "lifecycle")]
	[InlineData("Undetermined", false, 0, false, "none")]
	public void The_trigger_tag_takes_one_of_a_fixed_set(
		string verdict,
		bool parametersSet,
		int stateHasChangedCalls,
		bool lifecycle,
		string expected
	)
	{
		using var provider = CreateMeterFactory();
		var meterFactory = provider.MeterFactory();
		using var renders = meterFactory.Collect<long>(WhyDidYouRenderTelemetry.RendersInstrument);
		var triggers = new RenderTriggers(parametersSet, [], [], stateHasChangedCalls, lifecycle);

		new TelemetrySink(meterFactory).Write(
			Renders.Create(Enum.Parse<RenderVerdict>(verdict), triggers: triggers),
			new FakeSession("s"),
			_metricsOn
		);

		Assert.Equal(expected, Assert.Single(renders.GetMeasurementSnapshot()).Tags[WhyDidYouRenderTelemetry.TriggerTag]);
	}

	[Theory]
	[InlineData("FirstRender", true, true, 1, true, true, "first")]
	[InlineData("Necessary", true, true, 1, true, true, "intentional")]
	[InlineData("Necessary", true, true, 1, true, false, "event")]
	[InlineData("Necessary", true, false, 1, true, false, "state_has_changed")]
	[InlineData("Necessary", true, false, 0, true, false, "parameters")]
	public void When_causes_combine_the_trigger_tag_takes_the_first_in_the_documented_order(
		string verdict,
		bool parametersSet,
		bool hasEvent,
		int stateHasChangedCalls,
		bool lifecycle,
		bool intentional,
		string expected
	)
	{
		using var provider = CreateMeterFactory();
		var meterFactory = provider.MeterFactory();
		using var renders = meterFactory.Collect<long>(WhyDidYouRenderTelemetry.RendersInstrument);
		var triggers = new RenderTriggers(parametersSet, [], hasEvent ? ["Click"] : [], stateHasChangedCalls, lifecycle)
		{
			IsIntentional = intentional,
		};

		new TelemetrySink(meterFactory).Write(
			Renders.Create(Enum.Parse<RenderVerdict>(verdict), triggers: triggers),
			new FakeSession("s"),
			_metricsOn
		);

		Assert.Equal(expected, Assert.Single(renders.GetMeasurementSnapshot()).Tags[WhyDidYouRenderTelemetry.TriggerTag]);
	}

	[Fact]
	public void Render_time_is_recorded_in_seconds()
	{
		using var provider = CreateMeterFactory();
		var meterFactory = provider.MeterFactory();
		using var durations = meterFactory.Collect<double>(WhyDidYouRenderTelemetry.RenderDurationInstrument);

		new TelemetrySink(meterFactory).Write(Renders.Create(duration: TimeSpan.FromMilliseconds(250)), new FakeSession("s"), _metricsOn);

		Assert.Equal(0.25, Assert.Single(durations.GetMeasurementSnapshot()).Value, 3);
	}

	[Fact]
	public void The_sink_is_off_unless_OpenTelemetry_output_is_on()
	{
		using var provider = CreateMeterFactory();
		var meterFactory = provider.MeterFactory();
		var sink = new TelemetrySink(meterFactory);

		Assert.False(sink.IsEnabled(TrackingOptions.From(new WhyDidYouRenderConfig(), false)));
		Assert.True(sink.IsEnabled(_metricsOn));
		Assert.False(
			sink.IsEnabled(
				TrackingOptions.From(new WhyDidYouRenderConfig { Output = TrackingOutput.OpenTelemetry, EnableOtelMetrics = false }, false)
			)
		);
	}

	private static ServiceProvider CreateMeterFactory() => new ServiceCollection().AddMetrics().BuildServiceProvider();
}

/// <summary>The values of WhyDidYouRenderTelemetry's tag constants, found by reflection.</summary>
internal static class TelemetryTagNames
{
	public static readonly IReadOnlySet<string> All = typeof(WhyDidYouRenderTelemetry)
		.GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
		.Where(field => field.IsLiteral && field.Name.EndsWith("Tag", StringComparison.Ordinal))
		.Select(field => (string)field.GetRawConstantValue()!)
		.ToHashSet();
}

internal static class MeterFactoryProviderExtensions
{
	public static System.Diagnostics.Metrics.IMeterFactory MeterFactory(this ServiceProvider provider) =>
		provider.GetRequiredService<System.Diagnostics.Metrics.IMeterFactory>();

	/// <summary>Collects what one of the library's instruments records on meters from this factory.</summary>
	public static MetricCollector<T> Collect<T>(this System.Diagnostics.Metrics.IMeterFactory meterFactory, string instrument)
		where T : struct => new(meterFactory, WhyDidYouRenderTelemetry.MeterName, instrument);
}

/// <summary>Span tests listen to every ActivitySource in the process, so they run on their own.</summary>
[Collection(SharedGlobalStateCollection.Name)]
public sealed class TelemetrySpanTests : IDisposable
{
	private readonly ConcurrentQueue<Activity> _spans = new();
	private readonly ActivityListener _listener;
	private readonly ServiceProvider _meters = new ServiceCollection().AddMetrics().BuildServiceProvider();

	public TelemetrySpanTests()
	{
		_listener = new ActivityListener
		{
			ShouldListenTo = source => source.Name is WhyDidYouRenderTelemetry.ActivitySourceName or "Tests.Ambient",
			Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
			ActivityStopped = activity => _spans.Enqueue(activity),
		};
		ActivitySource.AddActivityListener(_listener);
	}

	public void Dispose()
	{
		_listener.Dispose();
		_meters.Dispose();
	}

	[Fact]
	public void No_spans_unless_asked_for()
	{
		Sink().Write(Renders.Create(), new FakeSession("s"), Options(TelemetrySpans.None));

		Assert.Empty(RenderSpans());
	}

	[Fact]
	public void Avoidable_mode_records_only_avoidable_renders()
	{
		var sink = Sink();

		sink.Write(Renders.Create(), new FakeSession("s"), Options(TelemetrySpans.Avoidable));
		sink.Write(
			Renders.Create(RenderVerdict.Avoidable, RenderReason.NoTrackedStateChanged, Renders.Event("Click")),
			new FakeSession("s"),
			Options(TelemetrySpans.Avoidable)
		);

		var span = Assert.Single(RenderSpans());
		Assert.Equal("avoidable", span.GetTagItem(WhyDidYouRenderTelemetry.VerdictTag));
	}

	[Fact]
	public void A_span_is_its_own_trace_linked_to_what_was_running_and_leaves_that_alone()
	{
		using var ambientSource = new ActivitySource("Tests.Ambient");
		using var ambient = ambientSource.StartActivity("circuit")!;
		var render = Renders.Create(duration: TimeSpan.FromMilliseconds(5));

		Sink().Write(render, new FakeSession("abc"), Options(TelemetrySpans.All));

		var span = Assert.Single(RenderSpans());
		Assert.Null(span.ParentId);
		Assert.NotEqual(ambient.TraceId, span.TraceId);
		Assert.Equal(ambient.Context, Assert.Single(span.Links).Context);
		Assert.Equal(TimeSpan.FromMilliseconds(5), span.Duration);
		Assert.Equal("abc", span.GetTagItem(WhyDidYouRenderTelemetry.SessionTag));
		Assert.Same(ambient, Activity.Current);
		Assert.Empty(ambient.TagObjects);
	}

	[Fact]
	public void A_span_carries_exactly_the_documented_tags()
	{
		Sink()
			.Write(
				Renders.Create(RenderVerdict.Avoidable, RenderReason.NoTrackedStateChanged, Renders.Event("Click")),
				new FakeSession("abc"),
				Options(TelemetrySpans.All)
			);

		var tags = Assert.Single(RenderSpans()).TagObjects.ToDictionary(tag => tag.Key, tag => tag.Value);
		var expected = new Dictionary<string, object?>
		{
			["whydidyourender.component"] = "Counter",
			["whydidyourender.trigger"] = "event",
			["whydidyourender.verdict"] = "avoidable",
			["whydidyourender.render_number"] = 3,
			["whydidyourender.session"] = "abc",
		};
		Assert.Equal(expected.OrderBy(tag => tag.Key), tags.OrderBy(tag => tag.Key));
	}

	[Fact]
	public void Every_span_tag_is_named_by_a_WhyDidYouRenderTelemetry_constant()
	{
		Sink().Write(Renders.Create(), new FakeSession("s"), Options(TelemetrySpans.All));

		var keys = Assert.Single(RenderSpans()).TagObjects.Select(tag => tag.Key);
		Assert.All(keys, key => Assert.Contains(key, TelemetryTagNames.All));
	}

	[Fact]
	public void With_metrics_off_and_spans_on_only_the_span_is_recorded()
	{
		var spansOnly = TestTrackingOptions.Default with { WritesTelemetryMetrics = false, TelemetrySpans = TelemetrySpans.All };
		var meterFactory = _meters.MeterFactory();
		using var renders = meterFactory.Collect<long>(WhyDidYouRenderTelemetry.RendersInstrument);
		using var durations = meterFactory.Collect<double>(WhyDidYouRenderTelemetry.RenderDurationInstrument);
		using var warnings = meterFactory.Collect<long>(WhyDidYouRenderTelemetry.WarningsInstrument);
		var sink = Sink();

		sink.Write(Renders.Create(duration: TimeSpan.FromMilliseconds(5)), new FakeSession("s"), spansOnly);
		sink.WriteWarning(Warnings.OffRendererThread(), new FakeSession("s"), spansOnly);

		Assert.True(sink.IsEnabled(spansOnly));
		Assert.Single(RenderSpans());
		Assert.Empty(renders.GetMeasurementSnapshot());
		Assert.Empty(durations.GetMeasurementSnapshot());
		Assert.Empty(warnings.GetMeasurementSnapshot());
	}

	private TelemetrySink Sink() => new(_meters.MeterFactory());

	private static TrackingOptions Options(TelemetrySpans spans) =>
		TrackingOptions.From(new WhyDidYouRenderConfig { Output = TrackingOutput.OpenTelemetry, OpenTelemetrySpans = spans }, false);

	private List<Activity> RenderSpans() => [.. _spans.Where(a => a.Source.Name == WhyDidYouRenderTelemetry.ActivitySourceName)];
}
