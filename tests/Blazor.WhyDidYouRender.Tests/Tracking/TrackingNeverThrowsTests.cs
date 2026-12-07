using Blazor.WhyDidYouRender.Tracking;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.HtmlRendering.Infrastructure;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging.Testing;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

/// <summary>
/// "Tracking never throws into your code", for failures <see cref="TrackerResilienceTests"/> and
/// <see cref="TrackingFailureLogTests"/> don't cause: in a failure's report, a log filter and the renderer's dispatcher.
/// </summary>
public class TrackingNeverThrowsTests
{
	[Fact]
	public void A_render_that_can_be_neither_recorded_nor_reported_is_still_drawn()
	{
		var tracking = new BrokenTrackingContext();

		var (component, _) = Render(tracking);
		component.Refresh();

		Assert.Equal([TrackingFailure.Render], tracking.FailedReports);
		Assert.Equal(2, component.Renders);
	}

	[Fact]
	public void A_log_filter_that_throws_never_reaches_whoever_logs()
	{
		using var loggerFactory = LoggerFactory.Create(builder =>
			builder.AddProvider(new FakeLoggerProvider()).AddFilter(_ => throw new InvalidOperationException("filter down"))
		);
		Assert.ThrowsAny<Exception>(() => loggerFactory.CreateLogger("app").IsEnabled(LogLevel.Debug));

		LogMessages.SessionStarted(NonThrowingLogger.Create(loggerFactory), "session");
	}

	[Fact]
	public void A_background_call_as_the_renderer_shuts_down_is_left_unreported()
	{
		var tracking = new RecordingTrackingContext();
		var (component, dispatcher) = Render(tracking);

		dispatcher.HasAccess = () => false;
		component.Tracker.BeforeStateHasChanged();

		Assert.Equal(1, dispatcher.RefusedWork);
		Assert.Empty(tracking.Warnings);
	}

	[Fact]
	public void A_call_is_still_counted_when_the_dispatcher_cannot_say_whose_thread_it_is()
	{
		var tracking = new RecordingTrackingContext();
		var (component, dispatcher) = Render(tracking);

		dispatcher.HasAccess = () => throw new InvalidOperationException("dispatcher down");
		component.Tracker.BeforeStateHasChanged();
		dispatcher.HasAccess = () => true;
		component.Refresh();

		Assert.Equal(1, tracking.LastFor<HostedGreeting>().Triggers.StateHasChangedCalls);
		Assert.Empty(tracking.Warnings);
	}

	private static (HostedGreeting Component, BreakableDispatcher Dispatcher) Render(IRenderTrackingContext tracking)
	{
		var services = new ServiceCollection().AddSingleton(tracking).BuildServiceProvider();
		var renderer = new RendererWithBreakableDispatcher(services);
		var component = new HostedGreeting(services);
		renderer.BeginRenderingComponent(component, ParameterView.Empty);
		return (component, renderer.BreakableDispatcher);
	}

	private sealed class BrokenTrackingContext : IRenderTrackingContext
	{
		public List<TrackingFailure> FailedReports { get; } = [];

		/// <summary>Good enough to start tracking a render, and then working out what to compare throws.</summary>
		public TrackingOptions Options { get; } = TestTrackingOptions.Default with { StateTrackedComponents = null! };

		public void Publish(RenderEvent renderEvent) => throw new InvalidOperationException("output down");

		public void PublishWarning(TrackingWarning warning) => throw new InvalidOperationException("output down");

		public void ReportFailure(TrackingFailure failure, Type componentType, Exception exception)
		{
			FailedReports.Add(failure);
			throw new InvalidOperationException("log down");
		}
	}

	private sealed class RendererWithBreakableDispatcher(IServiceProvider services)
		: StaticHtmlRenderer(services, NullLoggerFactory.Instance)
	{
		public BreakableDispatcher BreakableDispatcher { get; } = new();

		public override Dispatcher Dispatcher => BreakableDispatcher;
	}

	/// <summary>Takes no work, like one whose renderer has shut down, and says whose thread it is however a test wants.</summary>
	private sealed class BreakableDispatcher : Dispatcher
	{
		public Func<bool> HasAccess { get; set; } = () => true;

		public int RefusedWork { get; private set; }

		public override bool CheckAccess() => HasAccess();

		public override Task InvokeAsync(Action workItem) => throw Refuse();

		public override Task InvokeAsync(Func<Task> workItem) => throw Refuse();

		public override Task<TResult> InvokeAsync<TResult>(Func<TResult> workItem) => throw Refuse();

		public override Task<TResult> InvokeAsync<TResult>(Func<Task<TResult>> workItem) => throw Refuse();

		private ObjectDisposedException Refuse()
		{
			RefusedWork++;
			return new ObjectDisposedException("renderer");
		}
	}

	private sealed class HostedGreeting : ComponentBase
	{
		private readonly IServiceProvider _services;

		public HostedGreeting(IServiceProvider services) => (_services, Tracker) = (services, ComponentRenderTracker.Attach(this));

		public ComponentRenderTracker Tracker { get; }

		public int Renders { get; private set; }

		public void Refresh() => StateHasChanged();

		public override Task SetParametersAsync(ParameterView parameters)
		{
			Tracker.OnSetParameters(parameters, _services);
			return base.SetParametersAsync(parameters);
		}

		protected override void BuildRenderTree(RenderTreeBuilder builder) => Renders++;
	}
}
