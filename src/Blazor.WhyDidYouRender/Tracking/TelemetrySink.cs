using System.Diagnostics;
using System.Diagnostics.Metrics;
using Blazor.WhyDidYouRender.Configuration;

namespace Blazor.WhyDidYouRender.Tracking;

/// <summary>
/// Writes renders as OpenTelemetry metrics, and as spans when asked. Tags only ever take a fixed set of
/// values (plus the component's type name), so they can't blow up a metrics backend's cardinality.
/// It never tags or changes an <see cref="Activity"/> it didn't start.
/// </summary>
internal sealed class TelemetrySink : IRenderEventSink
{
	private static readonly ActivitySource _activitySource = new(
		WhyDidYouRenderTelemetry.ActivitySourceName,
		typeof(TelemetrySink).Assembly.GetName().Version?.ToString()
	);

	/// <summary>
	/// In seconds. OpenTelemetry's default boundaries are sized for milliseconds (0, 5, 10, 25...), so nearly every
	/// render would land between 0 and 5 seconds. 0.0167 is a frame at 60 fps.
	/// </summary>
	private static readonly InstrumentAdvice<double> _renderDurationBuckets = new()
	{
		HistogramBucketBoundaries = [0.0001, 0.00025, 0.0005, 0.001, 0.0025, 0.005, 0.01, 0.0167, 0.025, 0.05, 0.1, 0.25, 0.5, 1],
	};

	private readonly Counter<long> _renders;
	private readonly Histogram<double> _renderDuration;
	private readonly Counter<long> _warnings;

	public TelemetrySink(IMeterFactory meterFactory)
	{
		var meter = meterFactory.Create(WhyDidYouRenderTelemetry.MeterName);
		_renders = meter.CreateCounter<long>(
			WhyDidYouRenderTelemetry.RendersInstrument,
			unit: "{render}",
			description: "Tracked component renders."
		);
		_renderDuration = meter.CreateHistogram<double>(
			WhyDidYouRenderTelemetry.RenderDurationInstrument,
			unit: "s",
			description: "Time a component's BuildRenderTree took.",
			tags: null,
			advice: _renderDurationBuckets
		);
		_warnings = meter.CreateCounter<long>(
			WhyDidYouRenderTelemetry.WarningsInstrument,
			unit: "{warning}",
			description: "Warnings about what a tracked component did, such as calling StateHasChanged from a background thread."
		);
	}

	public string Name => "OpenTelemetry";

	public bool IsEnabled(TrackingOptions options) => options.WritesTelemetryMetrics || options.TelemetrySpans != TelemetrySpans.None;

	public void Write(RenderEvent renderEvent, IRenderTrackingSession session, TrackingOptions options)
	{
		var trigger = TriggerKind(renderEvent);
		var verdict = VerdictName(renderEvent.Verdict);

		var wantsMetrics = options.WritesTelemetryMetrics && (_renders.Enabled || _renderDuration.Enabled);
		if (wantsMetrics)
		{
			var tags = new TagList
			{
				{ WhyDidYouRenderTelemetry.ComponentTag, renderEvent.ComponentName },
				{ WhyDidYouRenderTelemetry.TriggerTag, trigger },
				{ WhyDidYouRenderTelemetry.VerdictTag, verdict },
			};
			_renders.Add(1, tags);
			if (renderEvent.Duration is { } duration)
				_renderDuration.Record(duration.TotalSeconds, tags);
		}

		var wantsSpan =
			options.TelemetrySpans == TelemetrySpans.All
			|| (options.TelemetrySpans == TelemetrySpans.Avoidable && renderEvent.Verdict == RenderVerdict.Avoidable);
		if (wantsSpan && _activitySource.HasListeners())
			RecordSpan(renderEvent, session, trigger, verdict);
	}

	/// <summary>
	/// Records the render as its own trace, after the fact, linked to whatever was running at the time. As a
	/// child it would hang off whatever trace was current: for a timer started in OnInitialized, that's a
	/// circuit trace that ended long ago, which would collect a span every tick.
	/// </summary>
	private static void RecordSpan(RenderEvent renderEvent, IRenderTrackingSession session, string trigger, string verdict)
	{
		var ambient = Activity.Current;
		var links = ambient is null ? null : new[] { new ActivityLink(ambient.Context) };
		var duration = renderEvent.Duration ?? TimeSpan.Zero;

		// Clearing Activity.Current for the call is how ActivitySource makes a root activity.
		Activity.Current = null;
		try
		{
			using var activity = _activitySource.StartActivity(
				WhyDidYouRenderTelemetry.RenderSpanName,
				ActivityKind.Internal,
				parentContext: default,
				tags: null,
				links: links,
				startTime: renderEvent.Timestamp - duration
			);
			if (activity is null)
				return;

			activity.SetTag(WhyDidYouRenderTelemetry.ComponentTag, renderEvent.ComponentName);
			activity.SetTag(WhyDidYouRenderTelemetry.TriggerTag, trigger);
			activity.SetTag(WhyDidYouRenderTelemetry.VerdictTag, verdict);
			activity.SetTag(WhyDidYouRenderTelemetry.RenderNumberTag, renderEvent.RenderNumber);
			activity.SetTag(WhyDidYouRenderTelemetry.SessionTag, session.Id);
			activity.SetEndTime(renderEvent.Timestamp.UtcDateTime);
		}
		finally
		{
			Activity.Current = ambient;
		}
	}

	public void WriteWarning(TrackingWarning warning, IRenderTrackingSession session, TrackingOptions options)
	{
		if (!options.WritesTelemetryMetrics || !_warnings.Enabled)
			return;

		_warnings.Add(
			1,
			new TagList
			{
				{ WhyDidYouRenderTelemetry.ComponentTag, warning.ComponentName },
				{ WhyDidYouRenderTelemetry.WarningTag, WarningName(warning.Kind) },
			}
		);
	}

	private static string WarningName(TrackingWarningKind kind) =>
		kind switch
		{
			TrackingWarningKind.StateHasChangedOffRendererThread => "state_has_changed_off_renderer_thread",
			_ => "unknown",
		};

	private static string TriggerKind(RenderEvent renderEvent)
	{
		var triggers = renderEvent.Triggers;
		if (renderEvent.Verdict == RenderVerdict.FirstRender)
			return "first";
		if (triggers.IsIntentional)
			return "intentional";
		if (triggers.Events.Count > 0)
			return "event";
		if (triggers.StateHasChangedCalls > 0)
			return "state_has_changed";
		if (triggers.ParametersSet)
			return "parameters";
		return triggers.IsLifecycleContinuation ? "lifecycle" : "none";
	}

	private static string VerdictName(RenderVerdict verdict) =>
		verdict switch
		{
			RenderVerdict.FirstRender => "first_render",
			RenderVerdict.Necessary => "necessary",
			RenderVerdict.Avoidable => "avoidable",
			_ => "undetermined",
		};
}
