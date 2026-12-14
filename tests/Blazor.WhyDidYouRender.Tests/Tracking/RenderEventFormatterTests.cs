using Blazor.WhyDidYouRender.Configuration;
using Blazor.WhyDidYouRender.Tracking;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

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
	[InlineData(new string[0], "it can't see inside Cart")]
	[InlineData(new[] { "_items" }, "it can't see inside _items and Cart")]
	public void Can_t_tell_names_injected_services(string[] fields, string expectedHeadline)
	{
		var render = Renders.Create(RenderVerdict.Undetermined, RenderReason.UnobservedState, Renders.Event("Add"), unobserved: fields) with
		{
			UnobservedServices = ["Cart"],
		};

		var view = RenderEventFormatter.Format(render, _normal);

		Assert.Equal(expectedHeadline, view.Headline);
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
