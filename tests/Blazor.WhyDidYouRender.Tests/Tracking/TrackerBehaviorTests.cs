using System.Runtime.CompilerServices;
using Blazor.WhyDidYouRender.Attributes;
using Blazor.WhyDidYouRender.Components;
using Blazor.WhyDidYouRender.Tracking;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

/// <summary>Everything about the tracker that isn't a verdict: where it hooks, when it stays out of the way, and failures.</summary>
public class TrackerBehaviorTests
{
	[Fact]
	public void A_component_that_never_calls_base_lifecycle_methods_is_still_tracked()
	{
		// Issue #10: v3 tracked renders in OnAfterRender, so an override without base.OnAfterRender hid them all.
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<NoBaseCalls>();

		cut.Find("button").Click();

		var renders = tracking.EventsFor<NoBaseCalls>();
		Assert.Equal(2, renders.Count);
		Assert.Equal(RenderVerdict.Necessary, renders[^1].Verdict);
		Assert.Empty(tracking.Failures);
	}

	[Fact]
	public void State_in_an_intermediate_base_class_is_tracked()
	{
		// Issue #10's other half: a shared base class between ComponentBase and the page hid its fields.
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<PopupPage>();

		cut.Find("button").Click();

		var render = tracking.LastFor<PopupPage>();
		Assert.Equal(RenderVerdict.Necessary, render.Verdict);
		Assert.Equal("_isOpen", Assert.Single(render.StateChanges).Name);
	}

	[Fact]
	public async Task A_hosted_tracker_on_a_plain_ComponentBase_sees_parameters_and_its_own_StateHasChanged()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<HostedComponent>(p => p.Add(c => c.Title, "a"));

		cut.Render(p => p.Add(c => c.Title, "b"));
		Assert.Equal(RenderVerdict.Necessary, tracking.LastFor<HostedComponent>().Verdict);

		await cut.InvokeAsync(cut.Instance.Refresh);
		var refresh = tracking.LastFor<HostedComponent>();
		Assert.Equal(1, refresh.Triggers.StateHasChangedCalls);
		// The tracker in the component's own field is no state it could fail to see.
		Assert.Equal((RenderVerdict.Avoidable, RenderReason.NoTrackedStateChanged), (refresh.Verdict, refresh.Reason));
	}

	[Fact]
	public void A_hosted_tracker_sees_state_changed_by_an_event_but_never_calls_an_event_render_avoidable()
	{
		// It can't see the event itself, so a render that changed nothing can't be judged.
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<HostedComponent>(p => p.Add(c => c.Title, "a"));

		cut.Find("#count").Click();
		Assert.Equal(RenderVerdict.Necessary, tracking.LastFor<HostedComponent>().Verdict);

		cut.Find("#nothing").Click();
		var render = tracking.LastFor<HostedComponent>();
		Assert.Equal(RenderVerdict.Undetermined, render.Verdict);
		Assert.Equal(RenderReason.NoObservedTrigger, render.Reason);
	}

	[Fact]
	public void Without_registered_services_a_tracked_component_renders_normally()
	{
		using var bunit = new BunitContext();

		var cut = bunit.Render<NoBaseCalls>();
		cut.Find("button").Click();

		Assert.Equal("1", cut.Find("span").TextContent);
	}

	[Fact]
	public void Disabled_tracking_publishes_nothing_and_re_enabling_starts_a_new_baseline()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create(TestTrackingOptions.Default with { Enabled = false });
		using var _ = bunit;
		var cut = bunit.Render<NoBaseCalls>();

		cut.Find("button").Click();
		Assert.Empty(tracking.EventsFor<NoBaseCalls>());

		tracking.Options = TestTrackingOptions.Default;
		cut.Find("button").Click();

		var render = Assert.Single(tracking.EventsFor<NoBaseCalls>());
		Assert.Equal(RenderVerdict.FirstRender, render.Verdict);
	}

	[Fact]
	public void Components_the_filter_excludes_are_not_tracked()
	{
		var options = TestTrackingOptions.Default with { Components = new ComponentFilter(null, [nameof(NoBaseCalls)]) };
		var (bunit, tracking) = RecordingTrackingContext.Create(options);
		using var _ = bunit;

		bunit.Render<NoBaseCalls>().Find("button").Click();

		Assert.Empty(tracking.EventsFor<NoBaseCalls>());
	}

	[Fact]
	public void A_field_that_fails_to_read_is_skipped_and_reported_once()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<BrokenGetter>();

		cut.Find("button").Click();
		cut.Find("button").Click();

		var render = tracking.LastFor<BrokenGetter>();
		Assert.Equal(RenderVerdict.Necessary, render.Verdict);
		Assert.Equal("_clicks", Assert.Single(render.StateChanges).Name);
		var failure = Assert.Single(tracking.Failures);
		Assert.Equal(TrackingFailure.State, failure.Failure);
		Assert.Equal(typeof(BrokenGetter), failure.ComponentType);
	}

	[Fact]
	public void A_failing_publish_never_breaks_the_render_and_stops_tracking_only_that_instance()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		tracking.ThrowOnPublish = new InvalidOperationException("sink down");
		var cut = bunit.Render<Unpublished>();

		// With publishing back, a render that's still tracked would show up.
		tracking.ThrowOnPublish = null;
		cut.Find("button").Click();
		cut.Find("button").Click();

		Assert.Equal("2", cut.Find("span").TextContent);
		Assert.Empty(tracking.EventsFor<Unpublished>());
		var failure = Assert.Single(tracking.Failures);
		Assert.Equal((TrackingFailure.Publish, typeof(Unpublished)), (failure.Failure, failure.ComponentType));

		bunit.Render<Unpublished>();
		Assert.Single(tracking.EventsFor<Unpublished>());
	}

	[Fact]
	public async Task Rapid_renders_are_marked_frequent()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create(TestTrackingOptions.Default with { FrequentRenderThreshold = 2 });
		using var _ = bunit;
		var (cut, clock) = RenderWithClock(bunit);

		await RefreshRepeatedly(cut, clock, times: 3, millisecondsApart: 100);

		var renders = tracking.EventsFor<ClockedComponent>();
		Assert.Equal([false, false, true, true], renders.Select(render => render.IsFrequent));
		Assert.Equal(4, renders[^1].RendersInLastSecond);
	}

	[Fact]
	public async Task A_frequent_render_says_how_many_there_really_were_in_the_last_second()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var (cut, clock) = RenderWithClock(bunit);

		await RefreshRepeatedly(cut, clock, times: 250, millisecondsApart: 10);
		Assert.Equal(100, tracking.LastFor<ClockedComponent>().RendersInLastSecond);

		// 990 ms later, only the render before the wait is still within the second.
		await RefreshRepeatedly(cut, clock, times: 1, millisecondsApart: 990);
		Assert.Equal(2, tracking.LastFor<ClockedComponent>().RendersInLastSecond);
	}

	[Fact]
	public async Task A_threshold_of_a_thousand_or_more_flags_the_renders_above_it()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create(TestTrackingOptions.Default with { FrequentRenderThreshold = 1_500 });
		using var _ = bunit;
		var (cut, clock) = RenderWithClock(bunit);

		await RefreshRepeatedly(cut, clock, times: 1_500, millisecondsApart: 0);

		var renders = tracking.EventsFor<ClockedComponent>();
		Assert.Equal((1_500, false), (renders[^2].RendersInLastSecond, renders[^2].IsFrequent));
		Assert.Equal((1_501, true), (renders[^1].RendersInLastSecond, renders[^1].IsFrequent));
	}

	[Fact]
	public async Task Counting_renders_keeps_one_entry_per_millisecond_of_the_last_second_however_many_there_are()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var (cut, clock) = RenderWithClock(bunit);

		for (var millisecond = 0; millisecond < 1_200; millisecond++)
		{
			await RefreshRepeatedly(cut, clock, times: 1, millisecondsApart: 1);
			await RefreshRepeatedly(cut, clock, times: 2, millisecondsApart: 0);
		}

		Assert.Equal(3_000, tracking.LastFor<ClockedComponent>().RendersInLastSecond);
		Assert.Equal(1_000, RendersByMillisecond(cut.Instance.Tracker).Count);
	}

	[UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_rendersByMillisecond")]
	private static extern ref Queue<(long Millisecond, int RendersBefore)> RendersByMillisecond(ComponentRenderTracker tracker);

	private static (IRenderedComponent<ClockedComponent> Cut, ManualClock Clock) RenderWithClock(BunitContext bunit)
	{
		var clock = new ManualClock();
		bunit.ComponentFactories.Add(type => type == typeof(ClockedComponent), _ => new ClockedComponent(clock));
		return (bunit.Render<ClockedComponent>(), clock);
	}

	private static Task RefreshRepeatedly(IRenderedComponent<ClockedComponent> cut, ManualClock clock, int times, int millisecondsApart) =>
		cut.InvokeAsync(() =>
		{
			for (var i = 0; i < times; i++)
			{
				clock.Milliseconds += millisecondsApart;
				cut.Instance.Refresh();
			}
		});

	[Fact]
	public void Render_duration_is_measured_only_when_asked_for()
	{
		var (withTiming, timed) = RecordingTrackingContext.Create();
		using (withTiming)
			withTiming.Render<NoBaseCalls>();
		Assert.NotNull(timed.LastFor<NoBaseCalls>().Duration);

		var (withoutTiming, untimed) = RecordingTrackingContext.Create(TestTrackingOptions.Default with { TrackRenderDuration = false });
		using (withoutTiming)
			withoutTiming.Render<NoBaseCalls>();
		Assert.Null(untimed.LastFor<NoBaseCalls>().Duration);
	}

#if NET9_0_OR_GREATER
	[Fact]
	public void The_renderer_that_drew_the_component_is_recorded()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		bunit.Renderer.SetRendererInfo(new RendererInfo("Server", isInteractive: true));

		bunit.Render<NoBaseCalls>();

		Assert.Equal("Server", tracking.LastFor<NoBaseCalls>().RendererName);
	}
#endif

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void A_tracked_component_can_be_collected_after_disposal(bool trackingEnabled)
	{
		var reference = RenderAndDispose(trackingEnabled);

		for (var i = 0; i < 3 && reference.IsAlive; i++)
		{
			GC.Collect();
			GC.WaitForPendingFinalizers();
		}

		Assert.False(reference.IsAlive);
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static WeakReference RenderAndDispose(bool trackingEnabled)
	{
		var (bunit, _) = RecordingTrackingContext.Create(TestTrackingOptions.Default with { Enabled = trackingEnabled });
		var cut = bunit.Render<NoBaseCalls>();
		cut.Find("button").Click();
		var reference = new WeakReference(cut.Instance);
		bunit.Dispose();
		return reference;
	}

	/// <summary>Its own type, because a failure is reported once per type and other tests render <see cref="NoBaseCalls"/>.</summary>
	private sealed class Unpublished : NoBaseCalls;

	private class NoBaseCalls : TrackedComponentBase
	{
		private int _clicks;

		protected override void OnInitialized() { }

		protected override void OnParametersSet() { }

		protected override void OnAfterRender(bool firstRender) { }

		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			builder.OpenElement(0, "button");
			builder.AddAttribute(1, "onclick", EventCallback.Factory.Create(this, () => _clicks++));
			builder.CloseElement();
			builder.OpenElement(2, "span");
			builder.AddContent(3, _clicks);
			builder.CloseElement();
		}
	}

	private abstract class PopupComponentBase : TrackedComponentBase
	{
		private bool _isOpen;

		protected bool IsOpen => _isOpen;

		protected void Toggle() => _isOpen = !_isOpen;
	}

	private sealed class PopupPage : PopupComponentBase
	{
		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			builder.OpenElement(0, "button");
			builder.AddAttribute(1, "onclick", EventCallback.Factory.Create(this, Toggle));
			builder.AddContent(2, IsOpen);
			builder.CloseElement();
		}
	}

	private sealed class HostedComponent : ComponentBase
	{
		private readonly ComponentRenderTracker _tracker;
		private int _clicks;

		public HostedComponent() => _tracker = ComponentRenderTracker.Attach(this);

		[Parameter]
		public string Title { get; set; } = "";

		[Inject, IgnoreState]
		private IServiceProvider Services { get; set; } = default!;

		public void Refresh()
		{
			_tracker.BeforeStateHasChanged();
			StateHasChanged();
		}

		public override Task SetParametersAsync(ParameterView parameters)
		{
			_tracker.OnSetParameters(parameters, Services);
			return base.SetParametersAsync(parameters);
		}

		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			builder.OpenElement(0, "button");
			builder.AddAttribute(1, "id", "count");
			builder.AddAttribute(2, "onclick", EventCallback.Factory.Create(this, () => _clicks++));
			builder.AddContent(3, $"{Title} {_clicks}");
			builder.CloseElement();
			builder.OpenElement(4, "button");
			builder.AddAttribute(5, "id", "nothing");
			builder.AddAttribute(6, "onclick", EventCallback.Factory.Create(this, () => { }));
			builder.CloseElement();
		}
	}

	/// <summary>A clock that only moves when a test moves it.</summary>
	private sealed class ManualClock : TimeProvider
	{
		public long Milliseconds { get; set; } = 5_000;

		public override long TimestampFrequency => 1_000_000;

		public override long GetTimestamp() => Milliseconds * 1_000;
	}

	private sealed class ClockedComponent : ComponentBase
	{
		public ClockedComponent(TimeProvider clock) => Tracker = ComponentRenderTracker.Attach(this, clock);

		public ComponentRenderTracker Tracker { get; }

		[Inject, IgnoreState]
		private IServiceProvider Services { get; set; } = default!;

		public void Refresh() => StateHasChanged();

		public override Task SetParametersAsync(ParameterView parameters)
		{
			Tracker.OnSetParameters(parameters, Services);
			return base.SetParametersAsync(parameters);
		}
	}

	private sealed class BrokenGetter : TrackedComponentBase
	{
		private int _clicks;

		[TrackState]
		public string Broken => throw new InvalidOperationException("getter failed");

		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			builder.OpenElement(0, "button");
			builder.AddAttribute(1, "onclick", EventCallback.Factory.Create(this, () => _clicks++));
			builder.AddContent(2, _clicks);
			builder.CloseElement();
		}
	}
}

/// <summary>Hot Reload replaces the process-wide catalog, so this runs on its own.</summary>
[Collection(SharedGlobalStateCollection.Name)]
public class TrackerHotReloadTests
{
	[Fact]
	public async Task Hot_reload_starts_a_new_baseline()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<Reloaded>();

		TrackedFieldCatalog.ClearCache(null);
		await cut.InvokeAsync(cut.Instance.Refresh);

		Assert.Equal(RenderVerdict.FirstRender, tracking.LastFor<Reloaded>().Verdict);
	}

	private sealed class Reloaded : TrackedComponentBase
	{
		private int _count = 1;

		public void Refresh() => StateHasChanged();

		protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, _count);
	}
}
