using Blazor.WhyDidYouRender.Configuration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace Blazor.WhyDidYouRender.Tracking;

/// <summary>
/// Registers the v4 tracking services. Internal until the cutover makes <c>AddWhyDidYouRender</c> call it.
/// Calling it more than once adds each service once; every call's configuration is applied.
/// </summary>
internal static class TrackingServiceCollectionExtensions
{
	public static IServiceCollection AddWhyDidYouRenderTracking(
		this IServiceCollection services,
		Action<WhyDidYouRenderConfig>? configure,
		IConfiguration? configuration
	)
	{
		ArgumentNullException.ThrowIfNull(services);

		var options = services.AddOptions<WhyDidYouRenderConfig>();
		if (configuration is not null)
			options.Bind(configuration);
		if (configure is not null)
			options.Configure(configure);

		services.AddLogging();
		services.AddMetrics();

		services.TryAddSingleton<WhyDidYouRenderOptionsHolder>();
		services.TryAddScoped<RenderTrackingSession>();
		services.TryAddScoped<IRenderTrackingContext>(provider => provider.GetRequiredService<RenderTrackingSession>());
		services.TryAddScoped<IRenderTrackingSession>(provider => provider.GetRequiredService<RenderTrackingSession>());
		services.TryAddEnumerable(ServiceDescriptor.Singleton<IRenderEventSink, LoggerSink>());
		services.TryAddEnumerable(ServiceDescriptor.Singleton<IRenderEventSink, TelemetrySink>());
		// Scoped: each circuit, request or app talks to its own browser through its own IJSRuntime.
		services.TryAddEnumerable(ServiceDescriptor.Scoped<IRenderEventSink, BrowserConsoleSink>());
		services.TryAddEnumerable(ServiceDescriptor.Singleton<IHostedService, StartupValidation>());
		return services;
	}
}
