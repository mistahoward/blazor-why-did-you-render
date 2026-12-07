using Blazor.WhyDidYouRender.Attributes;
using Blazor.WhyDidYouRender.Components;
using Blazor.WhyDidYouRender.Configuration;
using Blazor.WhyDidYouRender.Tracking;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

/// <summary>
/// An <c>Equals</c> someone wrote can compare less than the component shows, so equal values must not make a render
/// avoidable on its word alone.
/// </summary>
public class HandWrittenEqualityTests
{
	public static TheoryData<object, object> EqualButShowingSomethingElse() =>
		new()
		{
			{ new Entity(1, "Ada"), new Entity(1, "Grace") },
			{ new Order(7, new Entity(1, "Ada")), new Order(7, new Entity(1, "Grace")) },
			{ 1.5m, 1.50m },
		};

	[Theory]
	[MemberData(nameof(EqualButShowingSomethingElse))]
	public void A_parameter_that_is_equal_but_holds_something_else_changed(object before, object after)
	{
		Assert.True(before.Equals(after));

		RenderEvent render = PassTwice((dynamic)before, (dynamic)after);

		Assert.Equal(RenderVerdict.Necessary, render.Verdict);
		Assert.Equal(ParameterChangeKind.Changed, Assert.Single(render.Triggers.Parameters).Kind);
	}

	[Fact]
	public void A_parameter_holding_the_same_in_every_field_is_still_avoidable()
	{
		var render = PassTwice(new Order(7, new Entity(1, "Ada")), new Order(7, new Entity(1, "Ada")));

		Assert.Equal(RenderVerdict.Avoidable, render.Verdict);
		Assert.Equal(ParameterChangeKind.EqualValue, Assert.Single(render.Triggers.Parameters).Kind);
	}

	[Theory]
	[InlineData("#entity", "_entity")]
	[InlineData("#pair", "_pair")]
	[InlineData("#map", "_map")]
	[InlineData("#price", "_price")]
	[InlineData("#discount", "_discount")]
	public void State_replaced_by_an_equal_value_holding_something_else_changed(string button, string field)
	{
		var (bunit, tracking) = CreateContext();
		using var _ = bunit;
		var cut = bunit.Render<EntityHolder>();

		cut.Find(button).Click();

		var render = tracking.LastFor<EntityHolder>();
		Assert.Equal(RenderVerdict.Necessary, render.Verdict);
		Assert.Equal(field, Assert.Single(render.StateChanges).Name);
		Assert.Empty(tracking.Failures);
	}

	[Fact]
	public void State_replaced_by_one_holding_the_same_is_still_avoidable()
	{
		var (bunit, tracking) = CreateContext();
		using var _ = bunit;
		var cut = bunit.Render<EntityHolder>();

		cut.Find("#same").Click();

		Assert.Equal(RenderVerdict.Avoidable, tracking.LastFor<EntityHolder>().Verdict);
	}

	private static RenderEvent PassTwice<T>(T before, T after)
	{
		var (bunit, tracking) = CreateContext();
		using var _ = bunit;
		var cut = bunit.Render<ValueChild<T>>(p => p.Add(c => c.Value, before));

		cut.Render(p => p.Add(c => c.Value, after));

		Assert.Empty(tracking.Failures);
		return tracking.LastFor<ValueChild<T>>();
	}

	private static (BunitContext Bunit, RecordingTrackingContext Tracking) CreateContext() =>
		RecordingTrackingContext.Create(TrackingOptions.From(new WhyDidYouRenderConfig(), isBrowser: false));

	private sealed record Entity(int Id, string Name)
	{
		public bool Equals(Entity? other) => other?.Id == Id;

		public override int GetHashCode() => Id;
	}

	private sealed record Order(int Number, Entity Customer);

	private sealed class ValueChild<T> : TrackedComponentBase
	{
		[Parameter]
		public T? Value { get; set; }

		protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, Value);
	}

	private sealed class EntityHolder : TrackedComponentBase
	{
		[TrackState]
		private Entity _entity = new(1, "Ada");

		private (int, Entity) _pair = (1, new(1, "Ada"));

		[TrackState(TrackCollectionContents = true)]
		private Dictionary<int, Entity> _map = new() { [1] = new(1, "Ada") };

		private decimal _price = 1.5m;
		private decimal? _discount = 1.5m;

		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			AddButton(builder, "price", () => _price = 1.50m);
			AddButton(builder, "discount", () => _discount = 1.50m);
			AddButton(builder, "entity", () => _entity = new(1, "Grace"));
			AddButton(builder, "pair", () => _pair = (1, new(1, "Grace")));
			AddButton(builder, "map", () => _map = new() { [1] = new(1, "Grace") });
			AddButton(builder, "same", () => (_entity, _pair) = (new(1, "Ada"), (1, new(1, "Ada"))));
			builder.AddContent(10, $"{_entity.Name} {_pair.Item2.Name} {_map[1].Name} {_price} {_discount}");
		}

		private void AddButton(RenderTreeBuilder builder, string id, Action onClick)
		{
			builder.OpenElement(0, "button");
			builder.AddAttribute(1, "id", id);
			builder.AddAttribute(2, "onclick", EventCallback.Factory.Create(this, onClick));
			builder.CloseElement();
		}
	}
}
