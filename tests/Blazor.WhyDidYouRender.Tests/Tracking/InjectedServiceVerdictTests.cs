using Blazor.WhyDidYouRender.Attributes;
using Blazor.WhyDidYouRender.Components;
using Blazor.WhyDidYouRender.Tracking;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

/// <summary>
/// The tracker can't see inside an injected service, so an event in a component that has one is never called
/// avoidable, unless the service is one that never holds what a component shows, or is marked [IgnoreState].
/// </summary>
public class InjectedServiceVerdictTests
{
	[Fact]
	public void An_event_that_changes_an_injected_service_is_never_called_avoidable()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cart = new Cart();
		bunit.Services.AddSingleton(cart);
		var cut = bunit.Render<CartBadge>();

		cut.Find("#add").Click();

		Assert.Equal(1, cart.Count);
		var render = tracking.LastFor<CartBadge>();
		Assert.Equal((RenderVerdict.Undetermined, RenderReason.UnobservedState), (render.Verdict, render.Reason));
		Assert.Equal(["Cart"], render.UnobservedServices);
		Assert.Empty(render.UnobservedFields);
	}

	[Fact]
	public void A_service_marked_IgnoreState_does_not_stop_an_avoidable_verdict()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		bunit.Services.AddSingleton(new Cart());
		var cut = bunit.Render<IgnoringBadge>();

		cut.Find("#nothing").Click();

		var render = tracking.LastFor<IgnoringBadge>();
		Assert.Equal((RenderVerdict.Avoidable, RenderReason.NoTrackedStateChanged), (render.Verdict, render.Reason));
		Assert.Empty(render.UnobservedServices);
	}

	[Fact]
	public void Services_that_never_hold_render_state_do_not_stop_an_avoidable_verdict()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		bunit.Services.AddLogging();
		bunit.Services.AddSingleton(new HttpClient());
		var cut = bunit.Render<FrameworkServicesOnly>();

		cut.Find("#nothing").Click();

		var render = tracking.LastFor<FrameworkServicesOnly>();
		Assert.Equal((RenderVerdict.Avoidable, RenderReason.NoTrackedStateChanged), (render.Verdict, render.Reason));
		Assert.Empty(render.UnobservedServices);
		Assert.Empty(tracking.Failures);
	}

	internal sealed class Cart
	{
		public int Count { get; set; }
	}

	private sealed class CartBadge : TrackedComponentBase
	{
		[Inject]
		private Cart Cart { get; set; } = default!;

		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			Button(builder, this, 0, "add", () => Cart.Count++);
			builder.AddContent(10, Cart.Count);
		}
	}

	private sealed class IgnoringBadge : TrackedComponentBase
	{
		[Inject, IgnoreState]
		private Cart Cart { get; set; } = default!;

		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			Button(builder, this, 0, "nothing", () => { });
			builder.AddContent(10, Cart.GetHashCode());
		}
	}

	private sealed class FrameworkServicesOnly : TrackedComponentBase
	{
		[Inject]
		private ILogger<FrameworkServicesOnly> Logger { get; set; } = default!;

		[Inject]
		private IJSRuntime JS { get; set; } = default!;

		[Inject]
		private HttpClient Http { get; set; } = default!;

		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			Button(builder, this, 0, "nothing", () => Logger.LogTrace("clicked"));
			builder.AddContent(10, JS.GetHashCode() + Http.GetHashCode());
		}
	}

	private static void Button(RenderTreeBuilder builder, ComponentBase receiver, int sequence, string id, Action onClick)
	{
		builder.OpenElement(sequence, "button");
		builder.AddAttribute(sequence + 1, "id", id);
		builder.AddAttribute(sequence + 2, "onclick", EventCallback.Factory.Create(receiver, onClick));
		builder.CloseElement();
	}
}
