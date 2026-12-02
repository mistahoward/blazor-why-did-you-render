using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

namespace Blazor.WhyDidYouRender.Aspire;

/// <summary>
/// Adds WhyDidYouRender to an OpenTelemetry setup the app builds itself. <c>AddWhyDidYouRenderTelemetry</c> already
/// does this for the providers registered through <c>services.AddOpenTelemetry()</c>.
/// </summary>
public static class WhyDidYouRenderInstrumentationExtensions
{
	/// <summary>Collects WhyDidYouRender's render spans: its <see cref="WhyDidYouRenderTelemetry.ActivitySourceName"/> source.</summary>
	/// <param name="builder">The tracer provider being built.</param>
	/// <returns>The same builder, for chaining.</returns>
	public static TracerProviderBuilder AddWhyDidYouRenderInstrumentation(this TracerProviderBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);
		return builder.AddSource(WhyDidYouRenderTelemetry.ActivitySourceName);
	}

	/// <summary>Collects WhyDidYouRender's render metrics: its <see cref="WhyDidYouRenderTelemetry.MeterName"/> meter.</summary>
	/// <param name="builder">The meter provider being built.</param>
	/// <returns>The same builder, for chaining.</returns>
	public static MeterProviderBuilder AddWhyDidYouRenderInstrumentation(this MeterProviderBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);
		return builder.AddMeter(WhyDidYouRenderTelemetry.MeterName);
	}
}
