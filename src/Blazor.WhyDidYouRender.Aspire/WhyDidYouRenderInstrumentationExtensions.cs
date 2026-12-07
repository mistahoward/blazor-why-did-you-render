using Blazor.WhyDidYouRender.Configuration;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

namespace Blazor.WhyDidYouRender.Aspire;

/// <summary>
/// Adds WhyDidYouRender to an OpenTelemetry setup the app builds itself. <c>AddWhyDidYouRenderTelemetry</c> already
/// does this for the providers registered through <c>services.AddOpenTelemetry()</c>.
/// </summary>
/// <remarks>
/// These only collect. Nothing is recorded unless <see cref="WhyDidYouRenderConfig.Output"/> includes
/// <see cref="TrackingOutput.OpenTelemetry"/>:
/// <c>services.AddWhyDidYouRender(config => config.Output |= TrackingOutput.OpenTelemetry)</c>. The app also needs the
/// <c>OpenTelemetry</c> package and an exporter's, such as <c>OpenTelemetry.Exporter.OpenTelemetryProtocol</c>.
/// </remarks>
public static class WhyDidYouRenderInstrumentationExtensions
{
	/// <summary>Collects WhyDidYouRender's render spans: its <see cref="WhyDidYouRenderTelemetry.ActivitySourceName"/> source.</summary>
	/// <remarks>
	/// Needs <see cref="WhyDidYouRenderConfig.Output"/> to include <see cref="TrackingOutput.OpenTelemetry"/>, and
	/// <see cref="WhyDidYouRenderConfig.OpenTelemetrySpans"/> to ask for spans.
	/// </remarks>
	/// <param name="builder">The tracer provider being built.</param>
	/// <returns>The same builder, for chaining.</returns>
	public static TracerProviderBuilder AddWhyDidYouRenderInstrumentation(this TracerProviderBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);
		return builder.AddSource(WhyDidYouRenderTelemetry.ActivitySourceName);
	}

	/// <summary>Collects WhyDidYouRender's render metrics: its <see cref="WhyDidYouRenderTelemetry.MeterName"/> meter.</summary>
	/// <remarks>
	/// Needs <see cref="WhyDidYouRenderConfig.Output"/> to include <see cref="TrackingOutput.OpenTelemetry"/>, and in
	/// WebAssembly <c>&lt;MetricsSupport&gt;true&lt;/MetricsSupport&gt;</c> in the project file.
	/// </remarks>
	/// <param name="builder">The meter provider being built.</param>
	/// <returns>The same builder, for chaining.</returns>
	public static MeterProviderBuilder AddWhyDidYouRenderInstrumentation(this MeterProviderBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);
		return builder.AddMeter(WhyDidYouRenderTelemetry.MeterName);
	}
}
