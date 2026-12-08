using Blazor.WhyDidYouRender.Attributes;
using Blazor.WhyDidYouRender.Components;
using Blazor.WhyDidYouRender.Tracking;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

/// <summary>A StateHasChanged call that ShouldRender says no to asks for no render, so no later render counts it.</summary>
public class DeclinedStateHasChangedTests
{
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task A_declined_call_is_not_counted_on_the_next_render(bool isIntentional)
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<Board>();

		cut.Instance.DeclinesRenders = true;
		await cut.InvokeAsync(() => cut.Instance.Refresh(isIntentional));
		cut.Instance.DeclinesRenders = false;
		await cut.InvokeAsync(() => cut.Instance.Refresh(isIntentional: false));

		var triggers = Assert.Single(tracking.EventsFor<Board>().Skip(1)).Triggers;
		Assert.Equal((1, false), (triggers.StateHasChangedCalls, triggers.IsIntentional));
	}

	[Fact]
	public async Task A_declined_call_made_through_InvokeAsync_is_not_counted_as_one()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<Board>();

		cut.Instance.DeclinesRenders = true;
		await cut.Instance.RefreshViaInvokeAsync();
		cut.Instance.DeclinesRenders = false;
		await cut.InvokeAsync(() => cut.Instance.Refresh(isIntentional: false));

		var triggers = Assert.Single(tracking.EventsFor<Board>().Skip(1)).Triggers;
		Assert.Equal((1, 0), (triggers.StateHasChangedCalls, triggers.StateHasChangedViaInvokeAsync));
	}

	[Fact]
	public async Task A_declined_call_inside_an_accepted_one_takes_only_itself_back()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<Board>();

		cut.Instance.DuringNextShouldRender = () =>
		{
			cut.Instance.DeclinesRenders = true;
			cut.Instance.Refresh(isIntentional: true);
			cut.Instance.DeclinesRenders = false;
		};
		await cut.InvokeAsync(() => cut.Instance.Refresh(isIntentional: true));

		var render = Assert.Single(tracking.EventsFor<Board>().Skip(1));
		Assert.Equal((1, true), (render.Triggers.StateHasChangedCalls, render.Triggers.IsIntentional));
		Assert.Equal(RenderReason.Intentional, render.Reason);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task A_hosted_trackers_declined_call_does_not_land_on_a_render_an_event_asked_for(bool isIntentional)
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<HostedBoard>();

		cut.Instance.DeclinesRenders = true;
		await cut.InvokeAsync(() => cut.Instance.Refresh(isIntentional));
		cut.Instance.DeclinesRenders = false;
		cut.Find("button").Click();

		// A hosted tracker can't see the event, so nothing it saw asked for this render.
		var render = Assert.Single(tracking.EventsFor<HostedBoard>().Skip(1));
		Assert.Equal((RenderVerdict.Undetermined, RenderReason.NoObservedTrigger), (render.Verdict, render.Reason));
		Assert.Equal((0, false), (render.Triggers.StateHasChangedCalls, render.Triggers.IsIntentional));
	}

	[Fact]
	public void A_call_folded_into_a_queued_render_counts_there_even_if_ShouldRender_would_decline_it()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<HostedBoard>();

		// Renders wait for the handler to finish, so the first call's is queued when the second is made.
		cut.Instance.OnClick = () =>
		{
			cut.Instance.Refresh(isIntentional: false);
			cut.Instance.DeclinesRenders = true;
			cut.Instance.Refresh(isIntentional: true);
		};
		cut.Find("button").Click();

		var render = Assert.Single(tracking.EventsFor<HostedBoard>().Skip(1));
		Assert.Equal((2, true), (render.Triggers.StateHasChangedCalls, render.Triggers.IsIntentional));
	}

	[Fact]
	public async Task A_hosted_trackers_intentional_call_off_the_renderers_thread_is_only_reported()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<HostedBoard>();

		await Task.Run(() => Assert.ThrowsAny<InvalidOperationException>(() => cut.Instance.Refresh(isIntentional: true)));
		cut.Find("button").Click();

		var render = Assert.Single(tracking.EventsFor<HostedBoard>().Skip(1));
		Assert.Equal((0, false), (render.Triggers.StateHasChangedCalls, render.Triggers.IsIntentional));
		Assert.Equal(TrackingWarningKind.StateHasChangedOffRendererThread, Assert.Single(tracking.Warnings).Kind);
	}

	private sealed class Board : TrackedComponentBase
	{
		[IgnoreState]
		public bool DeclinesRenders { get; set; }

		[IgnoreState]
		public Action? DuringNextShouldRender { get; set; }

		public Task RefreshViaInvokeAsync() => InvokeAsync(StateHasChanged);

		public void Refresh(bool isIntentional)
		{
			if (isIntentional)
				StateHasChangedIntentionally();
			else
				StateHasChanged();
		}

		protected override bool ShouldRender()
		{
			var duringThisShouldRender = DuringNextShouldRender;
			DuringNextShouldRender = null;
			duringThisShouldRender?.Invoke();
			return !DeclinesRenders;
		}
	}

	private sealed class HostedBoard : ComponentBase
	{
		private readonly ComponentRenderTracker _tracker;

		public HostedBoard() => _tracker = ComponentRenderTracker.Attach(this);

		[IgnoreState]
		public bool DeclinesRenders { get; set; }

		[IgnoreState]
		public Action? OnClick { get; set; }

		[Inject, IgnoreState]
		private IServiceProvider Services { get; set; } = default!;

		public void Refresh(bool isIntentional)
		{
			if (isIntentional)
				_tracker.BeforeStateHasChangedIntentionally();
			else
				_tracker.BeforeStateHasChanged();
			StateHasChanged();
			_tracker.AfterStateHasChanged();
		}

		public override Task SetParametersAsync(ParameterView parameters)
		{
			_tracker.OnSetParameters(parameters, Services);
			return base.SetParametersAsync(parameters);
		}

		protected override bool ShouldRender() => !DeclinesRenders;

		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			builder.OpenElement(0, "button");
			builder.AddAttribute(1, "onclick", EventCallback.Factory.Create(this, () => OnClick?.Invoke()));
			builder.CloseElement();
		}
	}
}
