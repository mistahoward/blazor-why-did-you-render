using Blazor.WhyDidYouRender.Attributes;
using Blazor.WhyDidYouRender.Tracking;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

/// <summary>
/// The handler's name comes from a private Blazor field. If a Blazor release renames it, the event is still
/// counted under a fallback name and the component stays tracked; the missing field is reported once.
/// </summary>
public class EventHandlerFallbackTests
{
	[Fact]
	public void A_handler_that_cannot_be_read_is_counted_under_its_argument_type_and_tracking_goes_on()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<RenamedFieldButton>();

		cut.Find("button").Click();
		cut.Find("button").Click();

		var renders = tracking.EventsFor<RenamedFieldButton>();
		Assert.Equal(3, renders.Count);
		Assert.Equal(["MouseEventArgs"], renders[1].Triggers.Events);
		Assert.Equal(["MouseEventArgs"], renders[2].Triggers.Events);
		var failure = Assert.Single(tracking.Failures);
		Assert.Equal(TrackingFailure.EventHandlerName, failure.Failure);
		Assert.IsType<MissingFieldException>(failure.Exception);
	}

	[Fact]
	public void A_failure_that_stops_tracking_is_still_reported_after_the_fallback_was()
	{
		var (bunit, tracking) = RecordingTrackingContext.Create();
		using var _ = bunit;
		var cut = bunit.Render<FallbackThenBrokenButton>();

		cut.Find("button").Click();
		cut.Instance.ReadHandler = ReadAndBreak;
		cut.Find("button").Click();

		Assert.Equal([TrackingFailure.EventHandlerName, TrackingFailure.Event], tracking.Failures.Select(f => f.Failure).ToArray());
		Assert.Equal(2, tracking.EventsFor<FallbackThenBrokenButton>().Count);
	}

	private static MulticastDelegate ReadAsIfRenamed(ref EventCallbackWorkItem workItem) =>
		throw new MissingFieldException("EventCallbackWorkItem", "_delegate");

	private static MulticastDelegate ReadAndBreak(ref EventCallbackWorkItem workItem) =>
		throw new InvalidOperationException("not a missing field");

	private sealed class RenamedFieldButton : HostedButton;

	/// <summary>Its own type, so the once-per-type failure reports aren't shared with another test.</summary>
	private sealed class FallbackThenBrokenButton : HostedButton;

	/// <summary>Hosts a tracker and reads each handler with <see cref="ReadHandler"/>: by default, the way a renamed <c>_delegate</c> field would.</summary>
	private abstract class HostedButton : ComponentBase, IHandleEvent
	{
		private readonly ComponentRenderTracker _tracker;
		private int _clicks;

		protected HostedButton() => _tracker = ComponentRenderTracker.Attach(this);

		public ComponentRenderTracker.ReadEventHandler ReadHandler { get; set; } = ReadAsIfRenamed;

		[Inject, IgnoreState]
		private IServiceProvider Services { get; set; } = default!;

		public override Task SetParametersAsync(ParameterView parameters)
		{
			_tracker.OnSetParameters(parameters, Services);
			return base.SetParametersAsync(parameters);
		}

		Task IHandleEvent.HandleEventAsync(EventCallbackWorkItem callback, object? arg)
		{
			_tracker.OnEvent(callback, arg, isAfterAwait: false, ReadHandler);
			var task = callback.InvokeAsync(arg);
			StateHasChanged();
			return task;
		}

		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			builder.OpenElement(0, "button");
			builder.AddAttribute(1, "onclick", EventCallback.Factory.Create<MouseEventArgs>(this, () => _clicks++));
			builder.AddContent(2, _clicks);
			builder.CloseElement();
		}
	}
}
