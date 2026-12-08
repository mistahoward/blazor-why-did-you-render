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
	public void A_service_from_a_primary_constructor_is_reported_as_a_service()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		bunit.ComponentFactories.Add(() => new ConstructorBadge(new Cart()));
		var cut = bunit.Render<ConstructorBadge>();

		cut.Find("#add").Click();

		var render = tracking.LastFor<ConstructorBadge>();
		Assert.Equal((RenderVerdict.Undetermined, RenderReason.UnobservedState), (render.Verdict, render.Reason));
		Assert.Equal(["cart"], render.UnobservedServices);
		Assert.Empty(render.UnobservedFields);
	}

	[Fact]
	public void Reassigning_a_mutable_object_from_a_primary_constructor_is_cannot_tell()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		bunit.ComponentFactories.Add(() => new ConstructorBadge(new Cart()));
		var cut = bunit.Render<ConstructorBadge>();

		cut.Find("#replace").Click();

		var render = tracking.LastFor<ConstructorBadge>();
		Assert.Equal((RenderVerdict.Undetermined, RenderReason.UnobservedState), (render.Verdict, render.Reason));
	}

	[Fact]
	public void A_primary_constructor_service_marked_IgnoreState_does_not_stop_an_avoidable_verdict()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		bunit.ComponentFactories.Add(() => new IgnoringConstructorBadge(new Cart()));
		var cut = bunit.Render<IgnoringConstructorBadge>();

		cut.Find("#save").Click();

		var render = tracking.LastFor<IgnoringConstructorBadge>();
		Assert.Equal((RenderVerdict.Avoidable, RenderReason.NoTrackedStateChanged), (render.Verdict, render.Reason));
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

	[Fact]
	public async Task A_render_that_shows_what_an_in_process_runtime_returns_is_never_called_avoidable()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var browser = new Browser { Width = 800 };
		bunit.Services.AddSingleton<IJSInProcessRuntime>(browser);
		var cut = bunit.Render<WindowWidth>();

		browser.Width = 1024;
		await cut.InvokeAsync(cut.Instance.OnResize);

		Assert.Equal("1024", cut.Markup);
		var render = tracking.LastFor<WindowWidth>();
		Assert.Equal((RenderVerdict.Undetermined, RenderReason.UnobservedState), (render.Verdict, render.Reason));
		Assert.Equal(["JS"], render.UnobservedServices);
	}

	[Fact]
	public async Task An_in_process_runtime_kept_in_a_field_counts_too()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var browser = new Browser { Width = 800 };
		bunit.Services.AddSingleton<IJSRuntime>(browser);
		var cut = bunit.Render<WindowWidthFromAField>();

		browser.Width = 1024;
		await cut.InvokeAsync(cut.Instance.OnResize);

		Assert.Equal("1024", cut.Markup);
		var render = tracking.LastFor<WindowWidthFromAField>();
		Assert.Equal((RenderVerdict.Undetermined, RenderReason.UnobservedState), (render.Verdict, render.Reason));
		Assert.Equal(["_browser"], render.UnobservedFields);
	}

	[Fact]
	public void A_render_that_shows_a_service_taken_from_an_injected_provider_is_never_called_avoidable()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		bunit.Services.AddSingleton(new Cart());
		var cut = bunit.Render<LocatorBadge>();

		cut.Find("#add").Click();

		Assert.EndsWith("1", cut.Markup);
		var render = tracking.LastFor<LocatorBadge>();
		Assert.Equal((RenderVerdict.Undetermined, RenderReason.UnobservedState), (render.Verdict, render.Reason));
		Assert.Equal(["Services"], render.UnobservedServices);
	}

	[Fact]
	public void A_provider_kept_in_a_field_counts_too()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		bunit.Services.AddScoped<Cart>();
		var cut = bunit.Render<OwnScopeBadge>();

		cut.Find("#add").Click();

		Assert.EndsWith("1", cut.Markup);
		var render = tracking.LastFor<OwnScopeBadge>();
		Assert.Equal((RenderVerdict.Undetermined, RenderReason.UnobservedState), (render.Verdict, render.Reason));
		Assert.Equal(["_scoped"], render.UnobservedFields);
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

	private sealed class ConstructorBadge(Cart cart) : TrackedComponentBase
	{
		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			Button(builder, this, 0, "add", () => cart.Count++);
			Button(builder, this, 10, "replace", () => cart = new Cart());
			builder.AddContent(20, cart.Count);
		}
	}

	private sealed class IgnoringConstructorBadge([IgnoreState] Cart cart) : TrackedComponentBase
	{
		protected override void BuildRenderTree(RenderTreeBuilder builder) => Button(builder, this, 0, "save", () => cart.Count++);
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

	private sealed class WindowWidth : TrackedComponentBase
	{
		[Inject]
		private IJSInProcessRuntime JS { get; set; } = default!;

		public void OnResize() => StateHasChanged();

		protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, JS.Invoke<int>("getWidth"));
	}

	private sealed class WindowWidthFromAField : TrackedComponentBase
	{
		private IJSInProcessRuntime _browser = default!;

		[Inject]
		private IJSRuntime JS { get; set; } = default!;

		public void OnResize() => StateHasChanged();

		protected override void OnInitialized() => _browser = (IJSInProcessRuntime)JS;

		protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, _browser.Invoke<int>("getWidth"));
	}

	private sealed class LocatorBadge : TrackedComponentBase
	{
		[Inject]
		private IServiceProvider Services { get; set; } = default!;

		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			Button(builder, this, 0, "add", () => Services.GetRequiredService<Cart>().Count++);
			builder.AddContent(10, Services.GetRequiredService<Cart>().Count);
		}
	}

	private sealed class OwnScopeBadge : TrackedComponentBase
	{
		private IServiceProvider _scoped = default!;

		[Inject, IgnoreState]
		private IServiceScopeFactory Scopes { get; set; } = default!;

		protected override void OnInitialized() => _scoped = Scopes.CreateScope().ServiceProvider;

		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			Button(builder, this, 0, "add", () => _scoped.GetRequiredService<Cart>().Count++);
			builder.AddContent(10, _scoped.GetRequiredService<Cart>().Count);
		}
	}

	private sealed class Browser : IJSInProcessRuntime
	{
		public int Width { get; set; }

		public TResult Invoke<TResult>(string identifier, params object?[]? args) => (TResult)(object)Width;

		public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => throw new NotSupportedException();

		public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) =>
			throw new NotSupportedException();
	}

	private static void Button(RenderTreeBuilder builder, ComponentBase receiver, int sequence, string id, Action onClick)
	{
		builder.OpenElement(sequence, "button");
		builder.AddAttribute(sequence + 1, "id", id);
		builder.AddAttribute(sequence + 2, "onclick", EventCallback.Factory.Create(receiver, onClick));
		builder.CloseElement();
	}
}
