using System.Linq.Expressions;
using Blazor.WhyDidYouRender.Attributes;
using Blazor.WhyDidYouRender.Components;
using Blazor.WhyDidYouRender.Tracking;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.CompilerServices;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.DependencyInjection;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

/// <summary>The advice printed with a render, from real renders. A tip has to be true on every .NET version, for every render it's printed with.</summary>
public class TipTests
{
	private const string ParentRenderedTip =
		"When a parent renders, Blazor re-renders a child unless it can tell that no parameter changed, and it only can for strings, numbers and a few other types. If this render is expensive, override ShouldRender.";

	private const string FieldTip =
		"If a field or property doesn't change what this component shows, mark it [IgnoreState]. Mark collections [TrackState(TrackCollectionContents = true)] or use immutable records, so WhyDidYouRender can see changes inside them.";

	private const string ServiceTip =
		"If a service doesn't change what this component shows, mark it [IgnoreState], on its [Inject] property (an @inject line can't take it) or its primary constructor parameter.";

	private const string FieldAndServiceTip =
		"If a field, property or service doesn't change what this component shows, mark it [IgnoreState], a service on its [Inject] property (an @inject line can't take it) or its primary constructor parameter. Mark collections [TrackState(TrackCollectionContents = true)] or use immutable records, so WhyDidYouRender can see changes inside them.";

	private const string OwnedServiceTip =
		"For the one OwningComponentBase<TService> owns, inherit OwningComponentBase instead and keep the service in a marked field.";

	private const string ExpressionTip =
		"An expression, like the ValueExpression that @bind-Value passes, can't be compared. If this component doesn't use it, remove the parameter: @bind-Value only passes one to a component that has it.";

	[Fact]
	public void A_child_rendered_again_with_the_same_values_is_told_why_and_what_to_do() =>
		Assert.Equal(ParentRenderedTip, TipAfterTheParentRenders(() => new Address("Main Street")));

	/// <summary>What <see cref="ParentRenderedTip"/> says about Blazor, on a child the tracker has no part in.</summary>
	[Theory]
	[InlineData("string", false)]
	[InlineData("number", false)]
	[InlineData("record", true)]
	[InlineData("RenderFragment", true)]
	[InlineData("EventCallback with a new capturing lambda", true)]
#if NET10_0_OR_GREATER
	[InlineData("EventCallback with the same method", false)]
#else
	[InlineData("EventCallback with the same method", true)]
#endif
	public void Blazor_renders_a_child_again_unless_it_can_tell_that_the_parameter_is_the_same(string parameter, bool isRenderedAgain)
	{
		using var bunit = new BunitContext();
		var address = new Address("Main Street");
		RenderFragment fragment = _ => { };
		Func<object> pass = parameter switch
		{
			"string" => () => new string('a', 3),
			"number" => () => 1.5m,
			"record" => () => address,
			"RenderFragment" => () => fragment,
			"EventCallback with the same method" => () => EventCallback.Factory.Create(this, Save),
			_ => CallbackWithANewLambda,
		};
		var parent = bunit.Render<Parent<PlainChild>>(p => p.Add(c => c.Pass, pass));

		parent.Render();

		Assert.Equal(isRenderedAgain ? 2 : 1, parent.FindComponent<PlainChild>().RenderCount);
	}

	[Fact]
	public void An_injected_service_can_be_marked_where_it_is_declared() => Assert.Equal(ServiceTip, TipAfterASecondRender<InjectsCart>());

	[Fact]
	public void A_service_from_a_primary_constructor_can_be_marked_there() =>
		Assert.Equal(ServiceTip, TipAfterASecondRender(() => new CapturesCart(new Cart())));

	[Fact]
	public void A_service_a_constructor_puts_in_a_field_can_be_marked_on_the_field() =>
		Assert.Equal(FieldTip, TipAfterASecondRender(() => new KeepsCart(new Cart())));

	[Fact]
	public void A_service_and_a_field_get_one_tip_for_both() =>
		Assert.Equal(FieldAndServiceTip, TipAfterASecondRender<InjectsCartAndKeepsItems>());

	[Fact]
	public void The_service_a_component_owns_has_no_place_for_the_attribute_so_its_tip_makes_one() =>
		Assert.Equal($"{ServiceTip} {OwnedServiceTip}", TipAfterASecondRender<OwnsCart>());

	[Fact]
	public void A_component_bound_with_bind_Value_is_told_about_its_expression_not_about_records()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var parent = bunit.Render<BindsValue>();

		parent.Render();

		var render = tracking.LastFor<BoundInput>();
		Assert.Equal((2, RenderReason.ParameterCannotBeCompared), (render.RenderNumber, render.Reason));
		Assert.Equal(ExpressionTip, TipOf(render));
	}

	[Theory]
	[InlineData(ParentRenderedTip)]
	[InlineData(ServiceTip)]
	[InlineData(ExpressionTip)]
	public void The_output_doc_shows_the_tip_word_for_word(string tip) =>
		Assert.Contains($"Tip: {tip}", RepositoryFiles.Read("docs", "output.md"));

	private static string? TipAfterASecondRender<TComponent>(Func<TComponent>? create = null)
		where TComponent : ComponentBase
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		bunit.Services.AddScoped<Cart>();
		if (create is not null)
			bunit.ComponentFactories.Add(create);
		var cut = bunit.Render<TComponent>();

		cut.Render();

		var render = tracking.LastFor<TComponent>();
		Assert.Equal((2, RenderReason.UnobservedState), (render.RenderNumber, render.Reason));
		return TipOf(render);
	}

	private static string? TipAfterTheParentRenders<TValue>(Func<TValue> pass)
		where TValue : notnull
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var parent = bunit.Render<Parent<Child<TValue>>>(p => p.Add(c => c.Pass, () => pass()));

		parent.Render();

		Assert.Equal(2, tracking.EventsFor<Child<TValue>>().Count);
		return TipOf(tracking.LastFor<Child<TValue>>());
	}

	private static string? TipOf(RenderEvent render) => RenderEventFormatter.Format(render, TestTrackingOptions.Default).Tip;

	/// <summary>Not static, like a component's own handler: the compiler would keep one delegate for a static method.</summary>
	private void Save() => GC.KeepAlive(this);

	private object CallbackWithANewLambda()
	{
		var captured = new object();
		return EventCallback.Factory.Create(this, () => GC.KeepAlive(captured));
	}

	private sealed record Address(string Street);

	private sealed class Cart
	{
		public int Count { get; set; }
	}

	private sealed class InjectsCart : TrackedComponentBase
	{
		[Inject]
		public Cart Cart { get; set; } = default!;
	}

	private sealed class CapturesCart(Cart cart) : TrackedComponentBase
	{
		public int Count => cart.Count;
	}

	private sealed class KeepsCart : TrackedComponentBase
	{
		private readonly Cart _cart;

		public KeepsCart(Cart cart) => _cart = cart;

		public int Count => _cart.Count;
	}

	private sealed class InjectsCartAndKeepsItems : TrackedComponentBase
	{
		[Inject]
		public Cart Cart { get; set; } = default!;

		public List<string> Items { get; } = [];
	}

	private sealed class OwnsCart : OwningComponentBase<Cart>
	{
		private readonly ComponentRenderTracker _tracker;

		public OwnsCart() => _tracker = ComponentRenderTracker.Attach(this);

		[Inject, IgnoreState]
		public IServiceProvider Services { get; set; } = default!;

		public override Task SetParametersAsync(ParameterView parameters)
		{
			_tracker.OnSetParameters(parameters, Services);
			return base.SetParametersAsync(parameters);
		}
	}

	/// <summary>Passes what Razor writes for <c>&lt;BoundInput @bind-Value="_name" /&gt;</c>.</summary>
	private sealed class BindsValue : ComponentBase
	{
		private string _name = "a";

		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			builder.OpenComponent<BoundInput>(0);
			builder.AddComponentParameter(1, nameof(BoundInput.Value), _name);
			builder.AddComponentParameter(
				2,
				nameof(BoundInput.ValueChanged),
				EventCallback.Factory.Create(this, RuntimeHelpers.CreateInferredEventCallback(this, value => _name = value, _name))
			);
			builder.AddComponentParameter(3, nameof(BoundInput.ValueExpression), (Expression<Func<string>>)(() => _name));
			builder.CloseComponent();
		}
	}

	private sealed class BoundInput : TrackedComponentBase
	{
		[Parameter]
		public string Value { get; set; } = "";

		[Parameter]
		public EventCallback<string> ValueChanged { get; set; }

		[Parameter]
		public Expression<Func<string>>? ValueExpression { get; set; }
	}

	private sealed class Parent<TChild> : ComponentBase
		where TChild : IComponent
	{
		[Parameter]
		public Func<object> Pass { get; set; } = default!;

		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			builder.OpenComponent<TChild>(0);
			builder.AddComponentParameter(1, "Value", Pass());
			builder.CloseComponent();
		}
	}

	private sealed class PlainChild : ComponentBase
	{
		[Parameter]
		public object? Value { get; set; }
	}

	private sealed class Child<TValue> : TrackedComponentBase
	{
		[Parameter]
		public TValue? Value { get; set; }
	}
}
