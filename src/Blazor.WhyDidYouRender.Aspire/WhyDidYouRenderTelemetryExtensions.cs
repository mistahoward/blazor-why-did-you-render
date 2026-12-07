using Blazor.WhyDidYouRender.Configuration;
using Blazor.WhyDidYouRender.Extensions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

namespace Blazor.WhyDidYouRender.Aspire;

/// <summary>Sends WhyDidYouRender's renders to OpenTelemetry, for the Aspire dashboard or any OTLP backend.</summary>
public static class WhyDidYouRenderTelemetryExtensions
{
	/// <summary>
	/// Adds WhyDidYouRender if the app hasn't already, turns on its OpenTelemetry output, and adds its activity
	/// source and meter to the app's OpenTelemetry setup.
	/// </summary>
	/// <remarks>
	/// <para>
	/// OpenTelemetry output stays on whatever <see cref="WhyDidYouRenderConfig.Output"/> is set to elsewhere, before
	/// or after this call. To turn tracking off, set <see cref="WhyDidYouRenderConfig.Enabled"/> to <c>false</c>.
	/// Spans are still opt-in through <see cref="WhyDidYouRenderConfig.OpenTelemetrySpans"/>.
	/// </para>
	/// <para>
	/// The source and meter are added to whatever tracing and metrics the app sets up with
	/// <c>services.AddOpenTelemetry()</c>, as the Aspire service defaults do. Without that, nothing is collected.
	/// Calling this more than once is harmless.
	/// </para>
	/// <para>
	/// In WebAssembly, metrics also need <c>&lt;MetricsSupport&gt;true&lt;/MetricsSupport&gt;</c> in the project file,
	/// because .NET leaves them out there by default. Spans don't.
	/// </para>
	/// </remarks>
	/// <param name="services">The app's services. In WebAssembly and MAUI, use <c>builder.Services</c>.</param>
	/// <returns>The same services, for chaining.</returns>
	public static IServiceCollection AddWhyDidYouRenderTelemetry(this IServiceCollection services)
	{
		ArgumentNullException.ThrowIfNull(services);

		services.AddWhyDidYouRender();
		var isAlreadyAdded = services.Any(d => d.ServiceType == typeof(TelemetryRegistration));
		if (isAlreadyAdded)
			return services;

		services.AddSingleton<TelemetryRegistration>();
		// PostConfigure runs after every Configure, so a later Output = ... can't switch OpenTelemetry back off.
		services.PostConfigure<WhyDidYouRenderConfig>(config => config.Output |= TrackingOutput.OpenTelemetry);
		services.ConfigureOpenTelemetryTracerProvider(tracing => tracing.AddWhyDidYouRenderInstrumentation());
		services.ConfigureOpenTelemetryMeterProvider(metrics => metrics.AddWhyDidYouRenderInstrumentation());
		return services;
	}

	/// <summary>
	/// Adds WhyDidYouRender if the app hasn't already, turns on its OpenTelemetry output, and adds its activity
	/// source and meter to the app's OpenTelemetry setup. See
	/// <see cref="AddWhyDidYouRenderTelemetry(IServiceCollection)"/>.
	/// </summary>
	/// <typeparam name="TBuilder">The app's builder type.</typeparam>
	/// <param name="builder">The app's builder, such as <c>WebApplication.CreateBuilder(args)</c>.</param>
	/// <returns>The same builder, for chaining.</returns>
	public static TBuilder AddWhyDidYouRenderTelemetry<TBuilder>(this TBuilder builder)
		where TBuilder : IHostApplicationBuilder
	{
		ArgumentNullException.ThrowIfNull(builder);
		builder.Services.AddWhyDidYouRenderTelemetry();
		return builder;
	}

	/// <summary>Marks that <see cref="AddWhyDidYouRenderTelemetry(IServiceCollection)"/> has run, so a second call adds nothing.</summary>
	internal sealed class TelemetryRegistration;
}
