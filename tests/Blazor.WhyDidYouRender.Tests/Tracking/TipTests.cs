using System.Collections.Concurrent;
using System.Linq.Expressions;
using System.Reflection;
using System.Reflection.Emit;
using Blazor.WhyDidYouRender.Attributes;
using Blazor.WhyDidYouRender.Components;
using Blazor.WhyDidYouRender.Configuration;
using Blazor.WhyDidYouRender.Extensions;
using Blazor.WhyDidYouRender.Tracking;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

/// <summary>The advice printed with a render, from real renders. A tip has to be true on every .NET version, for every render it's printed with.</summary>
public class TipTests
{
	private const string ParentRenderedTip =
		"When a parent renders, Blazor re-renders a child unless it can tell that no parameter changed, and it only can for strings, numbers and a few other types. If this render is expensive, override ShouldRender.";
	private const string FieldTip =
		"If a field or property doesn't change what this component shows, mark it [IgnoreState]. Keep what the component shows in simple values, sealed immutable records, or plain collections of those marked [TrackState(TrackCollectionContents = true)].";
	private const string ParameterTip =
		"Pass what this component shows as simple values, sealed immutable records, or plain collections of those marked [TrackState(TrackCollectionContents = true)].";
	private const string ServiceTip =
		"If a service doesn't change what this component shows, mark it [IgnoreState], on its [Inject] property (an @inject line can't take it) or its primary constructor parameter.";
	private const string FieldAndServiceTip =
		"If a field, property or service doesn't change what this component shows, mark it [IgnoreState], a service on its [Inject] property (an @inject line can't take it) or its primary constructor parameter. Keep what the component shows in simple values, sealed immutable records, or plain collections of those marked [TrackState(TrackCollectionContents = true)].";
	private const string OwnedServiceTip =
		"For the one OwningComponentBase<TService> owns, inherit OwningComponentBase instead and keep the service in a marked field.";
	private const string ExpressionTip =
		"An expression, like the ValueExpression that @bind-Value passes, can't be compared. If this component doesn't use it, remove the parameter: @bind-Value only passes one to a component that has it.";

	[Fact]
	public void A_child_rendered_again_with_the_same_values_is_told_why_and_what_to_do() =>
		Assert.Equal(ParentRenderedTip, TipAfterPassing(() => new Address("Main Street")));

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
			_ => () => CallbackWithANewLambda(),
		};
		var parent = bunit.Render<Parent>(p => p.Add(c => c.Pass, pass));

		parent.Render();

		Assert.Equal(isRenderedAgain ? 2 : 1, parent.FindComponent<PlainChild>().RenderCount);
	}

	[Fact]
	public void A_service_is_told_where_it_can_be_marked_however_the_component_gets_it()
	{
		Assert.Equal(ServiceTip, TipAfterASecondRender<InjectsCartAndKeeps<int>>());
		Assert.Equal(ServiceTip, TipAfterASecondRender(create: () => new CapturesCart(new Cart())));
		Assert.Equal($"{ServiceTip} {OwnedServiceTip}", TipAfterASecondRender<OwnsCart>());
		Assert.Equal(FieldAndServiceTip, TipAfterASecondRender<InjectsCartAndKeeps<List<string>>>());
	}

	[Fact]
	public void A_component_bound_with_bind_Value_is_told_about_its_expression_not_about_records()
	{
		var name = "a";

		// Passes what Razor does for @bind-Value: the value, a callback, and a new expression each time.
		Assert.Equal(ExpressionTip, TipAfterASecondRender<BoundInput>(p => p.Bind(c => c.Value, name, value => name = value, () => name)));
	}

	/// <summary>A service that an ordinary constructor keeps is a field like any other, so the last one covers it.</summary>
	[Fact]
	public void A_field_gets_the_same_tip_whatever_it_holds() =>
		Assert.All(
			[
				TipAfterASecondRender<Keeps<PlainChild>>(),
				TipAfterASecondRender<Keeps<ElementReference>>(change: c => c.Value = new("just-set")),
				TipAfterASecondRender<Keeps<IJSInProcessObjectReference>>(),
				TipAfterASecondRender<Keeps<DotNetObjectReference<Cart>>>(),
				TipAfterASecondRender<Keeps<List<string>>>(),
				TipAfterASecondRender<Keeps<Cart>>(),
			],
			tip => Assert.Equal(FieldTip, tip)
		);

	[Fact]
	public void A_parameter_that_can_be_passed_another_way_is_told_how()
	{
		var (cart, items, component) = (new Cart(), new List<string>(), new PlainChild());

		Assert.Equal(ParameterTip, TipAfterPassing(() => cart));
		Assert.Equal(ParameterTip, TipAfterPassing(() => items));
		Assert.Equal(ParameterTip, TipAfterPassing(() => component));
	}

	[Fact]
	public void A_parameter_nobody_can_pass_another_way_gets_no_tip_even_next_to_one_that_can()
	{
		var (cart, text) = (new Cart(), "a");
		RenderFragment Fragment() => builder => builder.AddContent(0, text);
		var attributes = new Dictionary<string, object?> { ["onclick"] = CallbackWithANewLambda() };

		Assert.Null(TipAfterPassing(Fragment));
		Assert.Null(TipAfterPassing(CallbackWithANewLambda));
		Assert.Null(TipOfUncomparable((cart, cart), (Fragment(), Fragment())));
		Assert.Null(TipOfUncomparable((attributes, attributes)));
		Assert.Null(TipOfUncomparable((null, cart)));
	}

	[Fact]
	public void A_parameter_whose_type_cannot_be_read_gets_no_tip_and_the_browser_still_shows_every_render()
	{
		using var bunit = new BunitContext();
		bunit.Services.AddWhyDidYouRender(config => config.Output = TrackingOutput.BrowserConsole);
		// bUnit's own list of calls isn't safe to read while the sink's loop makes another one.
		var batches = new ConcurrentQueue<object?>();
		bool Record(JSRuntimeInvocation call)
		{
			batches.Enqueue(call.Arguments[0]);
			return true;
		}
		bunit.JSInterop.SetupModule(BrowserConsoleSink.ModulePath).SetupVoid("logBatch", Record).SetVoidResult();
		var unreadable = CreateValueWithAMissingFieldType();
		var cut = bunit.Render<Child<IValue>>(p => p.Add(c => c.Value, unreadable));

		cut.Render(p => p.Add(c => c.Value, unreadable));
		cut.Render(p => p.Add(c => c.Value, unreadable));

		string Sent() => string.Concat(batches);
		SpinWait.SpinUntil(() => Sent().Contains("render #3"), TimeSpan.FromSeconds(5));
		Assert.All(["render #1", "render #2", "render #3"], title => Assert.Contains(title, Sent()));
		Assert.Contains("Value can\\u0027t be compared", Sent());
		Assert.DoesNotContain("Tip:", Sent());
	}

	/// <summary>An object with a field of a type that can't be found, as when the assembly it's in wasn't deployed.</summary>
	private static IValue CreateValueWithAMissingFieldType()
	{
		var module = AssemblyBuilder.DefineDynamicAssembly(new("UnreadableValue"), AssemblyBuilderAccess.Run).DefineDynamicModule("Main");
		var value = module.DefineType("UnreadableValue", TypeAttributes.Public);
		value.DefineField("_missing", module.DefineType("Missing"), FieldAttributes.Private | FieldAttributes.InitOnly);
		value.AddInterfaceImplementation(typeof(IValue));
		return (IValue)Activator.CreateInstance(value.CreateType())!;
	}

	/// <summary>Public, so a type in another assembly can implement it.</summary>
	public interface IValue;

	[Theory]
	[InlineData(ParentRenderedTip)]
	[InlineData(ServiceTip)]
	[InlineData(ExpressionTip)]
	public void The_output_doc_shows_the_tip_word_for_word(string tip) =>
		Assert.Contains($"Tip: {tip}", RepositoryFiles.Read("docs", "output.md"));

	private static string? TipAfterPassing<TValue>(Func<TValue> value) =>
		TipAfterASecondRender<Child<TValue>>(p => p.Add(c => c.Value, value()));

	private static string? TipAfterASecondRender<TComponent>(
		Action<ComponentParameterCollectionBuilder<TComponent>>? pass = null,
		Func<TComponent>? create = null,
		Action<TComponent>? change = null
	)
		where TComponent : ComponentBase
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		bunit.Services.AddScoped<Cart>();
		if (create is not null)
			bunit.ComponentFactories.Add(create);
		var cut = bunit.Render(pass);

		change?.Invoke(cut.Instance);
		cut.Render(pass);

		return TipOf(tracking.EventsFor<TComponent>()[1]);
	}

	private static string? TipOfUncomparable(params (object? Previous, object? Current)[] values)
	{
		var parameters = values.Select(v => new ParameterChange("P", v.Previous, v.Current, ParameterChangeKind.CannotCompare, false));
		var triggers = new RenderTriggers(true, [.. parameters], [], 0, false);
		return TipOf(Renders.Create(RenderVerdict.Undetermined, RenderReason.ParameterCannotBeCompared, triggers));
	}

	private static string? TipOf(RenderEvent render) => RenderEventFormatter.Format(render, TestTrackingOptions.Default).Tip;

	/// <summary>Not static, like a component's own handler: the compiler would keep one delegate for a static method.</summary>
	private void Save() => GC.KeepAlive(this);

	private EventCallback CallbackWithANewLambda()
	{
		var captured = new object();
		return EventCallback.Factory.Create(this, () => GC.KeepAlive(captured));
	}

	private sealed record Address(string Street);

	private sealed class Cart
	{
		public int Count { get; set; }
	}

	private sealed class CapturesCart(Cart cart) : TrackedComponentBase
	{
		public int Count => cart.Count;
	}

	private sealed class Keeps<TValue> : TrackedComponentBase
	{
		public TValue? Value { get; set; }
	}

	private sealed class InjectsCartAndKeeps<TValue> : TrackedComponentBase
	{
		[Inject]
		public Cart Cart { get; set; } = default!;

		public TValue? Value { get; set; }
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

	private sealed class BoundInput : TrackedComponentBase
	{
		[Parameter]
		public string Value { get; set; } = "";

		[Parameter]
		public EventCallback<string> ValueChanged { get; set; }

		[Parameter]
		public Expression<Func<string>>? ValueExpression { get; set; }
	}

	private sealed class Child<TValue> : TrackedComponentBase
	{
		[Parameter]
		public TValue? Value { get; set; }
	}

	private sealed class PlainChild : ComponentBase
	{
		[Parameter]
		public object? Value { get; set; }
	}

	private sealed class Parent : ComponentBase
	{
		[Parameter]
		public Func<object> Pass { get; set; } = default!;

		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			builder.OpenComponent<PlainChild>(0);
			builder.AddComponentParameter(1, nameof(PlainChild.Value), Pass());
			builder.CloseComponent();
		}
	}
}
