using System.Collections;
using System.Collections.Immutable;
using System.Linq.Expressions;
using Blazor.WhyDidYouRender.Attributes;
using Blazor.WhyDidYouRender.Components;
using Blazor.WhyDidYouRender.Configuration;
using Blazor.WhyDidYouRender.Tracking;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

/// <summary>
/// Rules in docs/how-it-works.md that no other test pins. If one of these has to change, change the sentence it's about too.
/// </summary>
public class HowItWorksDocsTests
{
	/// <summary>One line for each field: what it's declared as and holds, and whether the tracker can see every change to it.</summary>
	private static readonly Dictionary<string, Func<Task>> _fields = new()
	{
		["interface"] = Field<IShape>(new Square(1), isSeen: false),
		["abstract class"] = Field<Shape>(new Circle(1), isSeen: false),
		["object"] = Field<object>("text", isSeen: false),
		["the same record, declared as itself"] = Field(new Circle(1), isSeen: true),
		["Task"] = Field(Task.FromResult("done"), isSeen: false),
		["tuple holding a list"] = Field((1, new List<int>()), isSeen: false),
		["EventCallback"] = Field(new EventCallback(null, () => { }), isSeen: false),
		["expression"] = Field<Expression<Func<int>>>(() => 1, isSeen: false),
		["delegate that takes something mutable"] = Field<Action<List<string>>>(_ => { }, isSeen: false),
		["delegate that returns something mutable"] = Field<Func<List<string>>>(() => new(), isSeen: false),
		["Func<Task>"] = Field<Func<Task>>(() => Task.CompletedTask, isSeen: false),
		["RenderFragment"] = Field<RenderFragment>(_ => { }, isSeen: true),
		["Type"] = Field(typeof(string), isSeen: true),
		["Uri"] = Field(new Uri("https://example.com"), isSeen: true),
		["any other delegate"] = Field<Func<string, int>>(text => text.Length, isSeen: true),
		["List<string>"] = Field(new List<string>(), isSeen: false),
		["ImmutableList<string>"] = Field(ImmutableList.Create("a"), isSeen: true),
		["marked ArrayList"] = MarkedField(new ArrayList { "a" }, isSeen: false),
		["marked IEnumerable<string>"] = MarkedField<IEnumerable<string>>(new List<string> { "a" }, isSeen: false),
		["marked IQueryable<string>"] = MarkedField(new List<string> { "a" }.AsQueryable(), isSeen: false),
		["marked IReadOnlyList<string>"] = MarkedField<IReadOnlyList<string>>(new List<string> { "a" }, isSeen: true),
	};

	public static TheoryData<string> Fields => [.. _fields.Keys];

	[Theory]
	[MemberData(nameof(Fields))]
	public Task A_field_goes_by_what_it_is_declared_as(string field) => _fields[field]();

	[Fact]
	public async Task A_parameter_declared_as_an_interface_is_unseen_even_if_what_it_holds_cannot_change()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<WithParameter>(p => p.Add(c => c.Value, new Square(1)));

		await cut.InvokeAsync(cut.Instance.Refresh);

		AssertCannotSeeInside(tracking.LastFor<WithParameter>(), "Value");
	}

	[Fact]
	public async Task With_state_tracking_off_every_field_is_unseen_but_an_ignored_one_and_a_readonly_one_that_cannot_change()
	{
		await AssertUnseen<Order>(new() { EnableStateTracking = false }, "_count", "_marked", "_items");
		await AssertUnseen<Order>(new() { ExcludeFromStateTracking = [nameof(Order)] }, "_count", "_marked", "_items");
		await AssertUnseen<Order>(new() { IncludeInStateTracking = ["SomethingElse"] }, "_count", "_marked", "_items");
		await AssertUnseen<OrderWithTheOptionOff>(new(), "_count", "_marked", "_items");
		await AssertUnseen<OrderThatOptsOut>(new(), "_count", "_marked", "_items");
	}

	[Fact]
	public async Task A_field_the_settings_or_the_attribute_leave_out_is_unseen()
	{
		await AssertUnseen<Order>(new() { AutoTrackFields = false }, "_count");
		await AssertUnseen<Order>(new() { MaxTrackedFieldsPerComponent = 2 }, "_count");
		await AssertUnseen<OrderWithALimit>(new(), "_count");
		await AssertUnseen<OrderWithItsOwnFieldsOnly>(new(), "_count");
	}

	[Fact]
	public async Task What_the_same_delegate_in_a_field_gives_back_is_not_seen_but_replacing_it_is()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var count = 1;
		var cut = bunit.Render<Calling>();
		await cut.InvokeAsync(() => cut.Instance.Show(() => count));
		Assert.Equal(RenderVerdict.Necessary, tracking.LastFor<Calling>().Verdict);

		count = 2;
		await cut.InvokeAsync(cut.Instance.Refresh);

		Assert.Equal("2", cut.Markup);
		Assert.Equal(RenderVerdict.Avoidable, tracking.LastFor<Calling>().Verdict);
	}

	[Fact]
	public void An_avoidable_render_both_the_component_and_its_parent_asked_for_gets_the_components_reason()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<Parent>();

		cut.Find("button").Click();

		var render = tracking.LastFor<Child>();
		Assert.Equal((2, true, 1), (render.RenderNumber, render.Triggers.ParametersSet, render.Triggers.Events.Count));
		Assert.Equal((RenderVerdict.Avoidable, RenderReason.NoTrackedStateChanged), (render.Verdict, render.Reason));
	}

	private static Func<Task> Field<T>(T value, bool isSeen) => () => AssertIsSeen<WithField<T>, T>(value, isSeen);

	private static Func<Task> MarkedField<T>(T value, bool isSeen) => () => AssertIsSeen<WithMarkedField<T>, T>(value, isSeen);

	private static async Task AssertIsSeen<TComponent, T>(T value, bool isSeen)
		where TComponent : Refreshable, IHolder<T>
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<TComponent>();
		await cut.InvokeAsync(() => cut.Instance.Show(value));

		await cut.InvokeAsync(cut.Instance.Refresh);

		var render = tracking.LastFor<TComponent>();
		Assert.Equal(3, render.RenderNumber);
		if (isSeen)
			Assert.Equal(RenderVerdict.Avoidable, render.Verdict);
		else
			AssertCannotSeeInside(render, "_value");
	}

	private static async Task AssertUnseen<TComponent>(WhyDidYouRenderConfig config, params string[] fields)
		where TComponent : Refreshable
	{
		var (bunit, tracking) = RecordingTrackingContext.Create(TrackingOptions.From(config, isBrowser: false));
		using var _ = bunit;
		var cut = bunit.Render<TComponent>();

		await cut.InvokeAsync(cut.Instance.Refresh);

		AssertCannotSeeInside(tracking.LastFor<TComponent>(), fields);
	}

	private static void AssertCannotSeeInside(RenderEvent render, params string[] fields)
	{
		Assert.Equal((RenderVerdict.Undetermined, RenderReason.UnobservedState), (render.Verdict, render.Reason));
		Assert.Equal(fields.Order(), render.UnobservedFields.Order());
	}

	private interface IShape;

	private sealed record Square(int Side) : IShape;

	private abstract record Shape;

	private sealed record Circle(int Radius) : Shape;

	private interface IHolder<in T>
	{
		void Show(T value);
	}

	private abstract class Refreshable : TrackedComponentBase
	{
		public void Refresh() => StateHasChanged();
	}

	private sealed class WithField<T> : Refreshable, IHolder<T>
	{
		private T? _value;

		public void Show(T value)
		{
			_value = value;
			StateHasChanged();
		}
	}

	private sealed class WithMarkedField<T> : Refreshable, IHolder<T>
	{
		[TrackState(TrackCollectionContents = true)]
		private T? _value;

		public void Show(T value)
		{
			_value = value;
			StateHasChanged();
		}
	}

	private sealed class WithParameter : Refreshable
	{
		[Parameter]
		public IShape? Value { get; set; }
	}

	private sealed class Calling : Refreshable
	{
		private Func<int> _count = () => 0;

		public void Show(Func<int> count)
		{
			_count = count;
			StateHasChanged();
		}

		protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, _count());
	}

	/// <summary>Renders again, and its child with it, whenever the child's button is clicked.</summary>
	private sealed class Parent : ComponentBase
	{
		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			builder.OpenComponent<Child>(0);
			builder.AddComponentParameter(1, nameof(Child.OnClick), EventCallback.Factory.Create(this, Ignore));
			// Blazor skips a child by itself when all it's passed is simple values.
			builder.AddComponentParameter(2, nameof(Child.Circle), new Circle(1));
			builder.CloseComponent();
		}

		private void Ignore() { }
	}

	private sealed class Child : TrackedComponentBase
	{
		[Parameter]
		public EventCallback OnClick { get; set; }

		[Parameter]
		public Circle? Circle { get; set; }

		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			builder.OpenElement(0, "button");
			builder.AddAttribute(1, "onclick", EventCallback.Factory.Create(this, () => OnClick.InvokeAsync()));
			builder.CloseElement();
		}
	}

	private class Order : Refreshable
	{
		private readonly string _title = "order";

		[TrackState(TrackCollectionContents = true)]
		private readonly List<string> _items = ["a"];

		[TrackState]
		private int _marked = 1;

		private int _count = 1;

		[IgnoreState]
		private int _ignored = 1;

		protected override void OnInitialized() => (_marked, _count, _ignored) = (2, 2, 2);

		protected override void BuildRenderTree(RenderTreeBuilder builder) =>
			builder.AddContent(0, $"{_title} {_items.Count} {_marked} {_count} {_ignored}");
	}

	[StateTrackingOptions(EnableStateTracking = false)]
	private sealed class OrderWithTheOptionOff : Order;

	[IgnoreStateTracking]
	private sealed class OrderThatOptsOut : Order;

	[StateTrackingOptions(MaxFields = 2)]
	private sealed class OrderWithALimit : Order;

	[StateTrackingOptions(TrackInheritedFields = false)]
	private sealed class OrderWithItsOwnFieldsOnly : Order;
}
