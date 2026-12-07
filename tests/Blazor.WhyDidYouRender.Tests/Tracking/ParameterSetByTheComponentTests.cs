using Blazor.WhyDidYouRender.Attributes;
using Blazor.WhyDidYouRender.Components;
using Blazor.WhyDidYouRender.Tracking;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

/// <summary>A component that assigns its own parameter, and what the parent passing one afterwards does to that change.</summary>
public class ParameterSetByTheComponentTests
{
	[Fact]
	public void Two_way_binding_a_record_the_parent_rebuilds_is_necessary_and_set_by_the_component()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<RangeParent>();

		cut.Find("button").Click();

		var render = tracking.LastFor<RangePicker>();
		Assert.Equal(2, render.RenderNumber);
		Assert.Equal(ParameterChangeKind.EqualValue, KindOf(render, nameof(RangePicker.Value)));
		AssertSetByTheComponent(render, nameof(RangePicker.Value), new Range(0, 10), new Range(5, 10));
		var shown = RenderEventFormatter.Format(render, tracking.Options).Changes.Single(c => c.Name == nameof(RangePicker.Value));
		Assert.Equal(("parameter", "set by the component"), (shown.Kind, shown.Note));
		Assert.Contains("Start = 0", shown.Previous);
		Assert.Contains("Start = 5", shown.Current);
		Assert.Empty(tracking.Failures);
	}

	[Fact]
	public void An_equal_record_the_component_never_touched_is_avoidable_beside_an_unchanged_parameter()
	{
		using var child = new TrackedChild<Child>(c => (c.Range, c.Label) = (new(0, 10), "same"));
		child.PassWithoutRendering(nameof(Child.Label), "same");

		var render = child.Pass(nameof(Child.Range), new Range(0, 10));

		AssertParametersUnchanged(render);
		Assert.Equal(ParameterChangeKind.EqualValue, KindOf(render, nameof(Child.Range)));
		Assert.Equal(ParameterChangeKind.Unchanged, KindOf(render, nameof(Child.Label)));
	}

	[Fact]
	public void A_record_the_component_sets_and_sets_back_has_not_changed_since_the_last_render()
	{
		using var child = new TrackedChild<Child>(c => c.Range = new(0, 10));

		child.Assign(c => c.Range = new(5, 10));
		child.Assign(c => c.Range = new(0, 10));

		AssertParametersUnchanged(child.Pass(nameof(Child.Range), new Range(0, 10)));
	}

	[Fact]
	public void A_record_the_component_replaces_in_OnParametersSet_is_set_by_the_component()
	{
		using var child = new TrackedChild<Child>(c => c.Range = new(0, 10));
		child.Assign(c => c.WhenParametersAreSet = () => c.Range = new(5, 10));

		var render = child.Pass(nameof(Child.Range), new Range(0, 10));

		Assert.Equal(ParameterChangeKind.EqualValue, KindOf(render, nameof(Child.Range)));
		AssertSetByTheComponent(render, nameof(Child.Range), new Range(0, 10), new Range(5, 10));
	}

	[Fact]
	public void A_record_its_Equals_calls_equal_is_still_set_by_the_component_when_it_holds_something_else()
	{
		using var child = new TrackedChild<Child>(c => c.Person = new(1, "Ada"));
		child.Assign(c => c.Person = new(1, "Grace"));

		var render = child.Pass(nameof(Child.Person), new Person(1, "Grace"));

		Assert.Equal(ParameterChangeKind.EqualValue, KindOf(render, nameof(Child.Person)));
		Assert.Equal(RenderVerdict.Necessary, render.Verdict);
		var change = Assert.Single(render.StateChanges);
		Assert.Equal((nameof(Child.Person), true), (change.Name, change.IsParameter));
		// By name: the two are equal as far as their own Equals goes.
		Assert.Equal(("Ada", "Grace"), (((Person)change.Previous!).Name, ((Person)change.Current!).Name));
	}

	[Fact]
	public void A_change_the_parent_rejects_is_a_parameter_change()
	{
		// Parameters are compared with what the component had, and it had its own new value.
		using var child = new TrackedChild<Child>(c => c.Range = new(0, 10));
		child.Assign(c => c.Range = new(5, 10));

		var render = child.Pass(nameof(Child.Range), new Range(0, 10));

		AssertChangedByTheParent(render, nameof(Child.Range));
	}

	[Fact]
	public void An_own_change_survives_several_equal_values_before_one_render()
	{
		using var child = new TrackedChild<Child>(c => c.Range = new(0, 10));
		child.Assign(c => c.Range = new(5, 10));
		child.PassWithoutRendering(nameof(Child.Range), new Range(5, 10));

		var render = child.Pass(nameof(Child.Range), new Range(5, 10));

		Assert.Equal(
			[ParameterChangeKind.EqualValue, ParameterChangeKind.EqualValue],
			render.Triggers.Parameters.Where(p => p.Name == nameof(Child.Range)).Select(p => p.Kind)
		);
		AssertSetByTheComponent(render, nameof(Child.Range), new Range(0, 10), new Range(5, 10));
	}

	[Fact]
	public void A_mutable_object_the_component_sets_and_the_parent_passes_back_cannot_be_compared()
	{
		using var child = new TrackedChild<ObjectChild>(c => c.Anything = new List<int>());
		var replacement = new List<int>();
		child.Assign(c => c.Anything = replacement);

		AssertCannotCompare(child.Pass(nameof(ObjectChild.Anything), replacement), nameof(ObjectChild.Anything));
	}

	[Fact]
	public void A_new_lambda_in_an_object_parameter_is_not_blamed_on_the_component()
	{
		using var child = new TrackedChild<ObjectChild>(c => c.Anything = () => 1);

		AssertCannotCompare(child.Pass(nameof(ObjectChild.Anything), () => 2), nameof(ObjectChild.Anything));
	}

	[Fact]
	public void In_reference_mode_an_equal_record_passed_back_is_the_parents_change()
	{
		using var child = new TrackedChild<Child>(c => c.ByReference = new(0, 10));
		child.Assign(c => c.ByReference = new(5, 10));

		AssertChangedByTheParent(child.Pass(nameof(Child.ByReference), new Range(5, 10)), nameof(Child.ByReference));
	}

	[Fact]
	public void A_collection_tracked_parameter_passed_back_with_the_same_items_is_necessary()
	{
		// Its items are compared with the ones the parent passed last time, so the parent's new list is the change.
		using var child = new TrackedChild<Child>(c => c.Items = ["a"]);
		child.Pass(nameof(Child.Items), new List<string> { "a" });
		child.Assign(c => c.Items = ["a", "b"]);

		AssertChangedByTheParent(child.Pass(nameof(Child.Items), new List<string> { "a", "b" }), nameof(Child.Items));
	}

	private static ParameterChangeKind KindOf(RenderEvent render, string name) =>
		Assert.Single(render.Triggers.Parameters, p => p.Name == name).Kind;

	private static void AssertSetByTheComponent(RenderEvent render, string name, object? previous, object? current)
	{
		Assert.Equal(RenderVerdict.Necessary, render.Verdict);
		Assert.Equal(new FieldChange(name, previous, current, IsParameter: true), Assert.Single(render.StateChanges));
	}

	private static void AssertChangedByTheParent(RenderEvent render, string name)
	{
		Assert.Equal(RenderVerdict.Necessary, render.Verdict);
		Assert.Contains(render.Triggers.Parameters, p => p.Name == name && p.Kind == ParameterChangeKind.Changed);
		Assert.Empty(render.StateChanges);
	}

	private static void AssertParametersUnchanged(RenderEvent render)
	{
		Assert.Equal((RenderVerdict.Avoidable, RenderReason.ParametersUnchanged), (render.Verdict, render.Reason));
		Assert.Empty(render.StateChanges);
	}

	private static void AssertCannotCompare(RenderEvent render, string name)
	{
		Assert.Equal((RenderVerdict.Undetermined, RenderReason.ParameterCannotBeCompared), (render.Verdict, render.Reason));
		Assert.Equal(ParameterChangeKind.CannotCompare, KindOf(render, name));
		Assert.Empty(render.StateChanges);
	}

	internal sealed record Range(int Start, int End);

	private sealed record Person(int Id, string Name)
	{
		public bool Equals(Person? other) => other?.Id == Id;

		public override int GetHashCode() => Id;
	}

	/// <summary>A rendered <see cref="Child"/> whose parameters the test sets as the component or passes as the parent.</summary>
	private sealed class TrackedChild<TChild> : IDisposable
		where TChild : Child
	{
		private readonly BunitContext _bunit;
		private readonly RecordingTrackingContext _tracking;
		private readonly IRenderedComponent<TChild> _cut;

		public TrackedChild(Action<TChild> initialize)
		{
			(_bunit, _tracking) = RecordingTrackingContext.Create();
			_cut = _bunit.Render<TChild>();
			Assign(initialize);
			_cut.Render();
		}

		public void Assign(Action<TChild> assign) => assign(_cut.Instance);

		public void PassWithoutRendering(string name, object value)
		{
			var rendersBefore = _tracking.EventsFor<TChild>().Count;
			_cut.Instance.SkipsRenders = true;
			_cut.Render(p => p.TryAdd(name, value));
			_cut.Instance.SkipsRenders = false;
			Assert.Equal(rendersBefore, _tracking.EventsFor<TChild>().Count);
		}

		public RenderEvent Pass(string name, object value)
		{
			var rendersBefore = _tracking.EventsFor<TChild>().Count;
			_cut.Render(p => p.TryAdd(name, value));
			Assert.Equal(rendersBefore + 1, _tracking.EventsFor<TChild>().Count);
			Assert.Empty(_tracking.Failures);
			return _tracking.LastFor<TChild>();
		}

		public void Dispose() => _bunit.Dispose();
	}

	private class Child : TrackedComponentBase
	{
		[Parameter]
		public Range? Range { get; set; }

		[Parameter]
		public Person? Person { get; set; }

		[Parameter, TrackState(MaxComparisonDepth = 0)]
		public Range? ByReference { get; set; }

		[Parameter, TrackState(TrackCollectionContents = true)]
		public List<string>? Items { get; set; }

		[Parameter]
		public string? Label { get; set; }

		[IgnoreState]
		public Action? WhenParametersAreSet { get; set; }

		[IgnoreState]
		public bool SkipsRenders { get; set; }

		protected override void OnParametersSet() => WhenParametersAreSet?.Invoke();

		protected override bool ShouldRender() => !SkipsRenders;
	}

	/// <summary>Its parameter can hold a mutable object, so no render of it is ever avoidable.</summary>
	private sealed class ObjectChild : Child
	{
		[Parameter]
		public object? Anything { get; set; }
	}

	/// <summary><c>&lt;RangePicker Value="@(new Range(_start, _end))" ValueChanged="OnRange" /></c></summary>
	private sealed class RangeParent : TrackedComponentBase
	{
		private int _start;
		private int _end = 10;

		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			builder.OpenComponent<RangePicker>(0);
			builder.AddComponentParameter(1, nameof(RangePicker.Value), new Range(_start, _end));
			builder.AddComponentParameter(2, nameof(RangePicker.ValueChanged), EventCallback.Factory.Create<Range>(this, OnRange));
			builder.CloseComponent();
		}

		private void OnRange(Range range) => (_start, _end) = range;
	}

	private sealed class RangePicker : TrackedComponentBase
	{
		[Parameter]
		public Range Value { get; set; } = default!;

		[Parameter]
		public EventCallback<Range> ValueChanged { get; set; }

		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			builder.OpenElement(0, "button");
			builder.AddAttribute(1, "onclick", EventCallback.Factory.Create(this, PickAsync));
			builder.AddContent(2, $"{Value.Start} to {Value.End}");
			builder.CloseElement();
		}

		private Task PickAsync() => ValueChanged.InvokeAsync(Value = new Range(5, 10));
	}
}
