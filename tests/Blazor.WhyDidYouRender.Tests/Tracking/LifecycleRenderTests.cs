using Blazor.WhyDidYouRender.Attributes;
using Blazor.WhyDidYouRender.Components;
using Blazor.WhyDidYouRender.Tracking;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

/// <summary>
/// Renders while OnInitializedAsync or OnParametersSetAsync is running or has just finished. The tracker can't tell whether it
/// asked for one, alone or along with an event or the parent, so it lists the method and never says avoidable.
/// </summary>
public class LifecycleRenderTests
{
	[Fact]
	public async Task A_click_that_changes_nothing_is_only_called_avoidable_once_loading_is_done()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<OrderPage>();

		cut.Find("#nothing").Click();
		AssertListsTheClickAndTheLifecycle(tracking.LastFor<OrderPage>());

		await cut.InvokeAsync(cut.Instance.Order.SetResult);
		await cut.InvokeAsync(cut.Instance.Lines.SetResult);
		cut.Find("#nothing").Click();

		var render = tracking.LastFor<OrderPage>();
		Assert.False(render.Triggers.IsLifecycleContinuation);
		Assert.Equal((RenderVerdict.Avoidable, RenderReason.NoTrackedStateChanged), (render.Verdict, render.Reason));
	}

	[Fact]
	public async Task The_reason_is_true_of_a_click_while_loading_and_of_the_render_once_it_is_done()
	{
		const string reason = "an async lifecycle method is running or has just finished";
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<OrderPage>();

		// OnInitializedAsync is running, and the click's render doesn't continue it.
		cut.Find("#nothing").Click();
		var click = tracking.LastFor<OrderPage>();
		AssertListsTheClickAndTheLifecycle(click);
		Assert.Equal(reason, RenderEventFormatter.Explain(click));

		// OnParametersSetAsync has nothing to wait for, so once OnInitializedAsync is done, neither is running.
		cut.Instance.Lines.SetResult();
		await cut.InvokeAsync(cut.Instance.Order.SetResult);
		var render = tracking.LastFor<OrderPage>();
		Assert.Equal(click.RenderNumber + 1, render.RenderNumber);
		Assert.Empty(render.Triggers.Events);
		Assert.Equal((RenderVerdict.Undetermined, RenderReason.LifecycleContinuation), (render.Verdict, render.Reason));
		Assert.Equal(reason, RenderEventFormatter.Explain(render));
	}

	[Fact]
	public void A_click_whose_render_the_lifecycle_asks_for_too_looks_the_same_as_one_it_does_not()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<OrderPage>();
		var rendersBefore = tracking.EventsFor<OrderPage>().Count;

		// OnInitializedAsync finishes inside the click, so Blazor asks for a render too, and OnParametersSetAsync starts waiting.
		cut.Find("#finish").Click();

		Assert.True(cut.Instance.IsWaitingForLines);
		Assert.Equal(rendersBefore + 1, tracking.EventsFor<OrderPage>().Count);
		AssertListsTheClickAndTheLifecycle(tracking.LastFor<OrderPage>());
	}

	[Fact]
	public void A_parent_render_while_loading_lists_the_lifecycle_too()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<OrderPage>(p => p.Add(c => c.Title, "a"));

		cut.Render(p => p.Add(c => c.Title, "a"));

		var render = tracking.LastFor<OrderPage>();
		Assert.True(render.Triggers.ParametersSet);
		Assert.True(render.Triggers.IsLifecycleContinuation);
		Assert.Equal((RenderVerdict.Undetermined, RenderReason.LifecycleContinuation), (render.Verdict, render.Reason));
	}

	[Fact]
	public async Task A_click_that_shows_what_the_lifecycle_loaded_out_of_sight_is_not_called_avoidable()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<RatesPage>();

		// Blazor doesn't render between two awaits of one method, so the click is the first to show the rate.
		await cut.InvokeAsync(cut.Instance.Rate.SetResult);
		Assert.EndsWith("0", cut.Markup);
		cut.Find("#nothing").Click();

		Assert.EndsWith("7", cut.Markup);
		AssertListsTheClickAndTheLifecycle(tracking.LastFor<RatesPage>());
	}

	[Fact]
	public async Task A_hosted_tracker_cannot_see_the_lifecycle()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<HostedPage>(p => p.Add(c => c.Title, "a"));

		cut.Render(p => p.Add(c => c.Title, "a"));
		var parentRender = tracking.LastFor<HostedPage>();
		await cut.InvokeAsync(cut.Instance.Loading.SetResult);
		var continuation = tracking.LastFor<HostedPage>();

		Assert.False(parentRender.Triggers.IsLifecycleContinuation);
		Assert.Equal((RenderVerdict.Avoidable, RenderReason.ParametersUnchanged), (parentRender.Verdict, parentRender.Reason));
		Assert.NotSame(parentRender, continuation);
		Assert.Equal((RenderVerdict.Undetermined, RenderReason.NoObservedTrigger), (continuation.Verdict, continuation.Reason));
	}

	private static void AssertListsTheClickAndTheLifecycle(RenderEvent render)
	{
		Assert.Equal((RenderVerdict.Undetermined, RenderReason.LifecycleContinuation), (render.Verdict, render.Reason));
		Assert.Single(render.Triggers.Events);
		Assert.True(render.Triggers.IsLifecycleContinuation);
	}

	private sealed class OrderPage : TrackedComponentBase
	{
		[Parameter]
		public string Title { get; set; } = "";

		[IgnoreState]
		public TaskCompletionSource Order { get; } = new();

		[IgnoreState]
		public TaskCompletionSource Lines { get; } = new();

		[IgnoreState]
		public bool IsWaitingForLines { get; private set; }

		protected override Task OnInitializedAsync() => Order.Task;

		protected override Task OnParametersSetAsync()
		{
			IsWaitingForLines = true;
			return Lines.Task;
		}

		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			Button(builder, this, 0, "nothing", () => { });
			Button(builder, this, 10, "finish", Order.SetResult);
			builder.AddContent(20, Title);
		}
	}

	private sealed class HostedPage : ComponentBase
	{
		private readonly ComponentRenderTracker _tracker;

		public HostedPage() => _tracker = ComponentRenderTracker.Attach(this);

		[Parameter]
		public string Title { get; set; } = "";

		[IgnoreState]
		public TaskCompletionSource Loading { get; } = new();

		[Inject, IgnoreState]
		private IServiceProvider Services { get; set; } = default!;

		public override Task SetParametersAsync(ParameterView parameters)
		{
			_tracker.OnSetParameters(parameters, Services);
			return base.SetParametersAsync(parameters);
		}

		protected override Task OnInitializedAsync() => Loading.Task;

		protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, Title);
	}

	/// <summary>Shows a static, which the tracker can't see.</summary>
	private sealed class RatesPage : TrackedComponentBase
	{
		private static int _rate;

		[IgnoreState]
		public TaskCompletionSource Rate { get; } = new();

		protected override async Task OnInitializedAsync()
		{
			_rate = 0;
			await Rate.Task;
			_rate = 7;
			await Task.Delay(Timeout.Infinite);
		}

		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			Button(builder, this, 0, "nothing", () => { });
			builder.AddContent(10, _rate);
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
