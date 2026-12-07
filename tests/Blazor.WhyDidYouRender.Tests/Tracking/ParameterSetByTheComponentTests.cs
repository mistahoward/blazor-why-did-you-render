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
	public void A_record_the_component_replaces_in_OnParametersSet_is_set_by_the_component()
	{
		using var child = new TrackedChild<Child>(c => c.Range = new(0, 10));
		child.Assign(c => c.WhenParametersAreSet = () => c.Range = new(5, 10));

		var render = child.Pass(nameof(Child.Range), new Range(0, 10));

		Assert.Equal(ParameterChangeKind.EqualValue, KindOf(render, nameof(Child.Range)));
		AssertSetByTheComponent(render, nameof(Child.Range), new Range(0, 10), new Range(5, 10));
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

	private static ParameterChangeKind KindOf(RenderEvent render, string name) =>
		Assert.Single(render.Triggers.Parameters, p => p.Name == name).Kind;

	private static void AssertSetByTheComponent(RenderEvent render, string name, object? previous, object? current)
	{
		Assert.Equal(RenderVerdict.Necessary, render.Verdict);
		Assert.Equal(new FieldChange(name, previous, current, IsParameter: true), Assert.Single(render.StateChanges));
	}

	internal sealed record Range(int Start, int End);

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

		[IgnoreState]
		public Action? WhenParametersAreSet { get; set; }

		[IgnoreState]
		public bool SkipsRenders { get; set; }

		protected override void OnParametersSet() => WhenParametersAreSet?.Invoke();

		protected override bool ShouldRender() => !SkipsRenders;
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
