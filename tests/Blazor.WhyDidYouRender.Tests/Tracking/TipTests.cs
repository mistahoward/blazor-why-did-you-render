using Blazor.WhyDidYouRender.Components;
using Blazor.WhyDidYouRender.Tracking;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

/// <summary>The advice printed with a render, from real renders. A tip has to be true on every .NET version, for every render it's printed with.</summary>
public class TipTests
{
	private const string ParentRenderedTip =
		"When a parent renders, Blazor re-renders a child unless it can tell that no parameter changed, and it only can for strings, numbers and a few other types. If this render is expensive, override ShouldRender.";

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
