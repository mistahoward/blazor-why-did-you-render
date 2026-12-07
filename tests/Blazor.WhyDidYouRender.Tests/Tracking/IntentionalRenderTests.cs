using Blazor.WhyDidYouRender.Attributes;
using Blazor.WhyDidYouRender.Components;
using Blazor.WhyDidYouRender.Tracking;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

/// <summary>
/// Issue #2: a render the component knows it needs, such as the "StateHasChanged sandwich" a component library
/// sometimes needs to show a refresh, can be marked with StateHasChangedIntentionally and is never called avoidable.
/// </summary>
public class IntentionalRenderTests
{
	[Fact]
	public async Task The_second_call_of_a_StateHasChanged_sandwich_is_avoidable_without_the_mark()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<TaskBoard>();

		await cut.InvokeAsync(() => cut.Instance.ValueChanged(5, markSecondCallIntentional: false));

		var renders = tracking.EventsFor<TaskBoard>();
		Assert.Equal(3, renders.Count);
		Assert.Equal(RenderVerdict.Necessary, renders[1].Verdict);
		Assert.Equal((RenderVerdict.Avoidable, RenderReason.NoTrackedStateChanged), (renders[2].Verdict, renders[2].Reason));
	}

	[Fact]
	public async Task Marking_the_second_call_intentional_makes_that_render_necessary()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<TaskBoard>();

		await cut.InvokeAsync(() => cut.Instance.ValueChanged(5, markSecondCallIntentional: true));

		var renders = tracking.EventsFor<TaskBoard>();
		Assert.Equal(3, renders.Count);
		Assert.Equal((RenderVerdict.Necessary, RenderReason.None), (renders[1].Verdict, renders[1].Reason));
		Assert.False(renders[1].Triggers.IsIntentional);
		Assert.Equal((RenderVerdict.Necessary, RenderReason.Intentional), (renders[2].Verdict, renders[2].Reason));
		Assert.True(renders[2].Triggers.IsIntentional);
		Assert.Equal(1, renders[2].Triggers.StateHasChangedCalls);
	}

	[Fact]
	public void A_call_in_OnAfterRenderAsync_is_reported_as_intentional()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;

		bunit.Render<RefreshesAfterFirstRender>();

		var renders = tracking.EventsFor<RefreshesAfterFirstRender>();
		Assert.Equal(2, renders.Count);
		Assert.Equal((RenderVerdict.Necessary, RenderReason.Intentional), (renders[1].Verdict, renders[1].Reason));
	}

	[Fact]
	public async Task A_render_that_ShouldRender_stops_drops_the_mark()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<TaskBoard>();

		cut.Instance.AllowRenders = false;
		await cut.InvokeAsync(cut.Instance.RefreshIntentionally);
		cut.Instance.AllowRenders = true;
		await cut.InvokeAsync(cut.Instance.Refresh);

		var renders = tracking.EventsFor<TaskBoard>();
		Assert.Equal(2, renders.Count);
		Assert.False(renders[1].Triggers.IsIntentional);
		Assert.Equal(RenderVerdict.Avoidable, renders[1].Verdict);
	}

	[Fact]
	public async Task A_mark_made_while_a_render_is_queued_applies_to_that_render()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<TaskBoard>();

		// Inside an event handler renders are batched: both calls queue one render, which runs after the handler.
		await cut.InvokeAsync(() => cut.Find("button").Click());

		var renders = tracking.EventsFor<TaskBoard>();
		Assert.Equal(2, renders.Count);
		Assert.True(renders[1].Triggers.IsIntentional);
		Assert.Equal(RenderReason.Intentional, renders[1].Reason);
	}

	[Fact]
	public async Task A_hosted_tracker_can_mark_a_render_intentional()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<HostedBoard>();

		await cut.InvokeAsync(cut.Instance.RefreshIntentionally);

		var renders = tracking.EventsFor<HostedBoard>();
		Assert.Equal(2, renders.Count);
		Assert.Equal((RenderVerdict.Necessary, RenderReason.Intentional), (renders[1].Verdict, renders[1].Reason));
	}

	/// <summary>The issue's example, with an int in place of the task list so the tracker can see every change.</summary>
	private sealed class TaskBoard : TrackedComponentBase
	{
		private int _version;

		public bool AllowRenders { get; set; } = true;

		public void ValueChanged(int version, bool markSecondCallIntentional)
		{
			_version = version;
			StateHasChanged();
			// A component library's Refresh() would go here.
			if (markSecondCallIntentional)
				StateHasChangedIntentionally();
			else
				StateHasChanged();
		}

		public void Refresh() => StateHasChanged();

		public void RefreshIntentionally() => StateHasChangedIntentionally();

		protected override bool ShouldRender() => AllowRenders;

		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			builder.OpenElement(0, "button");
			builder.AddAttribute(1, "onclick", EventCallback.Factory.Create(this, ClickTwiceOver));
			builder.AddContent(2, _version);
			builder.CloseElement();
		}

		private void ClickTwiceOver()
		{
			StateHasChanged();
			StateHasChangedIntentionally();
		}
	}

	private sealed class RefreshesAfterFirstRender : TrackedComponentBase
	{
		protected override Task OnAfterRenderAsync(bool firstRender)
		{
			if (firstRender)
				StateHasChangedIntentionally();
			return Task.CompletedTask;
		}

		protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, "board");
	}

	private sealed class HostedBoard : ComponentBase
	{
		private readonly ComponentRenderTracker _tracker;

		public HostedBoard() => _tracker = ComponentRenderTracker.Attach(this);

		[Inject, IgnoreState]
		private IServiceProvider Services { get; set; } = default!;

		public void RefreshIntentionally()
		{
			_tracker.BeforeStateHasChangedIntentionally();
			StateHasChanged();
		}

		public override Task SetParametersAsync(ParameterView parameters)
		{
			_tracker.OnSetParameters(parameters, Services);
			return base.SetParametersAsync(parameters);
		}

		protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, "hosted");
	}
}
