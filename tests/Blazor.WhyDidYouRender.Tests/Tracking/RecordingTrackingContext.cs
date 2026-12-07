using Blazor.WhyDidYouRender.Tracking;
using Bunit;
using Microsoft.Extensions.DependencyInjection;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

/// <summary>A tracking context that keeps every event and failure, for tests to assert on.</summary>
internal sealed class RecordingTrackingContext : IRenderTrackingContext
{
	private readonly List<RenderEvent> _events = [];
	private readonly List<TrackingWarning> _warnings = [];
	private readonly List<(TrackingFailure Failure, Type ComponentType, Exception Exception)> _failures = [];

	public TrackingOptions Options { get; set; } = TestTrackingOptions.Default;

	/// <summary>Throws from <see cref="Publish"/> when set, to test that a failing sink can't break a render.</summary>
	public Exception? ThrowOnPublish { get; set; }

	public IReadOnlyList<(TrackingFailure Failure, Type ComponentType, Exception Exception)> Failures
	{
		get
		{
			lock (_failures)
				return [.. _failures];
		}
	}

	/// <summary>Creates a bUnit context with this tracking context registered, as AddWhyDidYouRender will in v4.</summary>
	public static (BunitContext Bunit, RecordingTrackingContext Tracking) Create(TrackingOptions? options = null)
	{
		var tracking = new RecordingTrackingContext { Options = options ?? TestTrackingOptions.Default };
		var bunit = new BunitContext();
		bunit.Services.AddSingleton<IRenderTrackingContext>(tracking);
		return (bunit, tracking);
	}

	public IReadOnlyList<RenderEvent> EventsFor<TComponent>()
	{
		lock (_events)
			return [.. _events.Where(e => e.ComponentType == typeof(TComponent))];
	}

	public RenderEvent LastFor<TComponent>() => EventsFor<TComponent>()[^1];

	public void Publish(RenderEvent renderEvent)
	{
		if (ThrowOnPublish is not null)
			throw ThrowOnPublish;
		lock (_events)
			_events.Add(renderEvent);
	}

	public IReadOnlyList<TrackingWarning> Warnings
	{
		get
		{
			lock (_warnings)
				return [.. _warnings];
		}
	}

	public void PublishWarning(TrackingWarning warning)
	{
		lock (_warnings)
			_warnings.Add(warning);
	}

	public void ReportFailure(TrackingFailure failure, Type componentType, Exception exception)
	{
		lock (_failures)
			_failures.Add((failure, componentType, exception));
	}
}
