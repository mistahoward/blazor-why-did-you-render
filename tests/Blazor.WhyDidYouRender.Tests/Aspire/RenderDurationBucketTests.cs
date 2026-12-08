using Blazor.WhyDidYouRender.Aspire;
using Blazor.WhyDidYouRender.Configuration;
using Blazor.WhyDidYouRender.Tests.Tracking;
using Blazor.WhyDidYouRender.Tracking;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry;
using OpenTelemetry.Metrics;

namespace Blazor.WhyDidYouRender.Tests.Aspire;

/// <summary>
/// A real OpenTelemetry SDK sorts render times into buckets that tell a fast render from a slow one. Its default
/// buckets start at 0, 5 and 10, which for a value in seconds puts every render in one bucket.
/// </summary>
[Collection(SharedGlobalStateCollection.Name)]
public class RenderDurationBucketTests
{
	[Fact]
	public void Renders_from_microseconds_to_a_dropped_frame_land_in_different_buckets()
	{
		var filled = FilledBuckets(0.05, 0.2, 1.5, 12, 40);

		Assert.Equal(["(0, 0.0001]: 1", "(0.0001, 0.00025]: 1", "(0.001, 0.0025]: 1", "(0.01, 0.0167]: 1", "(0.025, 0.05]: 1"], filled);
	}

	[Fact]
	public void A_one_millisecond_render_lands_at_or_below_five_milliseconds()
	{
		Assert.Equal(["(0.0005, 0.001]: 1"], FilledBuckets(1));
	}

	[Fact]
	public void A_render_that_fits_in_a_60_fps_frame_is_told_from_one_that_does_not()
	{
		Assert.Equal(["(0.01, 0.0167]: 1", "(0.0167, 0.025]: 1"], FilledBuckets(16.6, 17));
	}

	/// <summary>Records renders that took this long through the sink the app registers, and returns the buckets that got any.</summary>
	private static List<string> FilledBuckets(params double[] milliseconds)
	{
		var exported = new List<Metric>();
		using var bunit = new BunitContext();
		bunit.Services.AddWhyDidYouRenderTelemetry();
		bunit.Services.AddOpenTelemetry().WithMetrics(metrics => metrics.AddInMemoryExporter(exported));
		var meterProvider = bunit.Services.GetRequiredService<MeterProvider>();
		var sink = bunit.Services.GetServices<IRenderEventSink>().OfType<TelemetrySink>().Single();
		var options = TrackingOptions.From(new WhyDidYouRenderConfig { Output = TrackingOutput.OpenTelemetry }, false);

		foreach (var duration in milliseconds)
			sink.Write(Renders.Create(duration: TimeSpan.FromMilliseconds(duration)), new FakeSession("s"), options);
		meterProvider.ForceFlush();

		var renderDuration = Assert.Single(exported, m => m.Name == WhyDidYouRenderTelemetry.RenderDurationInstrument);
		Assert.Equal("s", renderDuration.Unit);
		var filled = new List<string>();
		foreach (ref readonly var point in renderDuration.GetMetricPoints())
		{
			var lowerBound = "0";
			foreach (var bucket in point.GetHistogramBuckets())
			{
				var upperBound = FormattableString.Invariant($"{bucket.ExplicitBound}");
				if (bucket.BucketCount > 0)
					filled.Add($"({lowerBound}, {upperBound}]: {bucket.BucketCount}");
				lowerBound = upperBound;
			}
		}
		return filled;
	}
}
