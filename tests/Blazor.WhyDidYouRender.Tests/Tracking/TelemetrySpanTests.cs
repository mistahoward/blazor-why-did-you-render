using System.Collections.Concurrent;
using System.Diagnostics;
using Blazor.WhyDidYouRender.Configuration;
using Blazor.WhyDidYouRender.Tracking;
using Microsoft.Extensions.DependencyInjection;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

/// <summary>Span tests listen to every ActivitySource in the process, so they run on their own.</summary>
[Collection(SharedGlobalStateCollection.Name)]
public sealed class TelemetrySpanTests : IDisposable
{
	private readonly ConcurrentQueue<Activity> _spans = new();
	private readonly ActivityListener _listener;
	private readonly ServiceProvider _meters = new ServiceCollection().AddMetrics().BuildServiceProvider();

	public TelemetrySpanTests()
	{
		_listener = new ActivityListener
		{
			ShouldListenTo = source => source.Name is WhyDidYouRenderTelemetry.ActivitySourceName or "Tests.Ambient",
			Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
			ActivityStopped = activity => _spans.Enqueue(activity),
		};
		ActivitySource.AddActivityListener(_listener);
	}

	public void Dispose()
	{
		_listener.Dispose();
		_meters.Dispose();
	}

	[Fact]
	public void No_spans_unless_asked_for()
	{
		Sink().Write(Renders.Create(), new FakeSession("s"), Options(TelemetrySpans.None));

		Assert.Empty(RenderSpans());
	}

	[Theory]
	[InlineData(TelemetrySpans.Avoidable)]
	[InlineData(TelemetrySpans.All)]
	public void Asking_for_spans_records_none_until_Output_includes_OpenTelemetry(TelemetrySpans spans)
	{
		var sink = Sink();
		var avoidable = Renders.Create(RenderVerdict.Avoidable, RenderReason.NoTrackedStateChanged, Renders.Event("Click"));

		sink.Write(avoidable, new FakeSession("s"), Options(spans, TrackingOutput.Both));
		Assert.Empty(RenderSpans());

		sink.Write(avoidable, new FakeSession("s"), Options(spans, TrackingOutput.Both | TrackingOutput.OpenTelemetry));
		Assert.Single(RenderSpans());
	}

	[Fact]
	public void Avoidable_mode_records_only_avoidable_renders()
	{
		var sink = Sink();

		sink.Write(Renders.Create(), new FakeSession("s"), Options(TelemetrySpans.Avoidable));
		sink.Write(
			Renders.Create(RenderVerdict.Avoidable, RenderReason.NoTrackedStateChanged, Renders.Event("Click")),
			new FakeSession("s"),
			Options(TelemetrySpans.Avoidable)
		);

		var span = Assert.Single(RenderSpans());
		Assert.Equal("avoidable", span.GetTagItem(WhyDidYouRenderTelemetry.VerdictTag));
	}

	[Fact]
	public void A_span_is_its_own_trace_linked_to_what_was_running_and_leaves_that_alone()
	{
		using var ambientSource = new ActivitySource("Tests.Ambient");
		using var ambient = ambientSource.StartActivity("circuit")!;
		var render = Renders.Create(duration: TimeSpan.FromMilliseconds(5));

		Sink().Write(render, new FakeSession("abc"), Options(TelemetrySpans.All));

		var span = Assert.Single(RenderSpans());
		Assert.Null(span.ParentId);
		Assert.NotEqual(ambient.TraceId, span.TraceId);
		Assert.Equal(ambient.Context, Assert.Single(span.Links).Context);
		Assert.Equal(TimeSpan.FromMilliseconds(5), span.Duration);
		Assert.Equal("abc", span.GetTagItem(WhyDidYouRenderTelemetry.SessionTag));
		Assert.Same(ambient, Activity.Current);
		Assert.Empty(ambient.TagObjects);
	}

	[Fact]
	public void A_span_carries_exactly_the_documented_tags()
	{
		Sink()
			.Write(
				Renders.Create(RenderVerdict.Avoidable, RenderReason.NoTrackedStateChanged, Renders.Event("Click")),
				new FakeSession("abc"),
				Options(TelemetrySpans.All)
			);

		var tags = Assert.Single(RenderSpans()).TagObjects.ToDictionary(tag => tag.Key, tag => tag.Value);
		var expected = new Dictionary<string, object?>
		{
			["whydidyourender.component"] = "Counter",
			["whydidyourender.trigger"] = "event",
			["whydidyourender.verdict"] = "avoidable",
			["whydidyourender.render_number"] = 3,
			["whydidyourender.session"] = "abc",
		};
		Assert.Equal(expected.OrderBy(tag => tag.Key), tags.OrderBy(tag => tag.Key));
	}

	[Fact]
	public void Every_span_tag_is_named_by_a_WhyDidYouRenderTelemetry_constant()
	{
		Sink().Write(Renders.Create(), new FakeSession("s"), Options(TelemetrySpans.All));

		var keys = Assert.Single(RenderSpans()).TagObjects.Select(tag => tag.Key);
		Assert.All(keys, key => Assert.Contains(key, TelemetryTagNames.All));
	}

	[Fact]
	public void With_metrics_off_and_spans_on_only_the_span_is_recorded()
	{
		var spansOnly = TestTrackingOptions.Default with { WritesTelemetryMetrics = false, TelemetrySpans = TelemetrySpans.All };
		var meterFactory = _meters.MeterFactory();
		using var renders = meterFactory.Collect<long>(WhyDidYouRenderTelemetry.RendersInstrument);
		using var durations = meterFactory.Collect<double>(WhyDidYouRenderTelemetry.RenderDurationInstrument);
		using var warnings = meterFactory.Collect<long>(WhyDidYouRenderTelemetry.WarningsInstrument);
		var sink = Sink();

		sink.Write(Renders.Create(duration: TimeSpan.FromMilliseconds(5)), new FakeSession("s"), spansOnly);
		sink.WriteWarning(Warnings.OffRendererThread(), new FakeSession("s"), spansOnly);

		Assert.True(sink.IsEnabled(spansOnly));
		Assert.Single(RenderSpans());
		Assert.Empty(renders.GetMeasurementSnapshot());
		Assert.Empty(durations.GetMeasurementSnapshot());
		Assert.Empty(warnings.GetMeasurementSnapshot());
	}

	private TelemetrySink Sink() => new(_meters.MeterFactory());

	private static TrackingOptions Options(TelemetrySpans spans, TrackingOutput output = TrackingOutput.OpenTelemetry) =>
		TrackingOptions.From(new WhyDidYouRenderConfig { Output = output, OpenTelemetrySpans = spans }, false);

	private List<Activity> RenderSpans() => [.. _spans.Where(a => a.Source.Name == WhyDidYouRenderTelemetry.ActivitySourceName)];
}
