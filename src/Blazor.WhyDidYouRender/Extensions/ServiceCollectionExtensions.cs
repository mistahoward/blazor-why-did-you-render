using System.Diagnostics.CodeAnalysis;
using System.Diagnostics.Metrics;
using Blazor.WhyDidYouRender.Configuration;
using Blazor.WhyDidYouRender.Tracking;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Blazor.WhyDidYouRender.Extensions;

/// <summary>Adds WhyDidYouRender to an app's services.</summary>
/// <remarks>
/// This is the whole setup: once it's registered, every component that inherits from
/// <see cref="Components.TrackedComponentBase"/> is tracked, on Server, WebAssembly, static SSR and MAUI
/// Hybrid alike. Calling it more than once registers each service once and applies every call's settings.
/// </remarks>
public static partial class ServiceCollectionExtensions
{
	/// <summary>Adds WhyDidYouRender with its default settings.</summary>
	/// <param name="services">The app's services.</param>
	/// <returns>The same services, for chaining.</returns>
	public static IServiceCollection AddWhyDidYouRender(this IServiceCollection services) =>
		AddTracking(services, configuration: null, configureOptions: null);

	/// <summary>Adds WhyDidYouRender with settings set in code.</summary>
	/// <param name="services">The app's services.</param>
	/// <param name="configureOptions">Sets the settings.</param>
	/// <returns>The same services, for chaining.</returns>
	public static IServiceCollection AddWhyDidYouRender(this IServiceCollection services, Action<WhyDidYouRenderConfig> configureOptions)
	{
		ArgumentNullException.ThrowIfNull(configureOptions);
		return AddTracking(services, configuration: null, configureOptions);
	}

	/// <summary>
	/// Adds WhyDidYouRender with settings read from configuration. On Server, the settings follow the
	/// configuration when it reloads.
	/// </summary>
	/// <param name="services">The app's services.</param>
	/// <param name="configuration">
	/// The section holding the settings, such as <c>builder.Configuration.GetSection("WhyDidYouRender")</c>.
	/// Null is the same as an empty section: it sets nothing.
	/// </param>
	/// <returns>The same services, for chaining.</returns>
	public static IServiceCollection AddWhyDidYouRender(this IServiceCollection services, IConfiguration? configuration) =>
		AddTracking(services, configuration, configureOptions: null);

	/// <summary>
	/// Adds WhyDidYouRender with settings read from configuration, then adjusted in code. What
	/// <paramref name="configureOptions"/> sets wins over the configuration.
	/// </summary>
	/// <param name="services">The app's services.</param>
	/// <param name="configuration">
	/// The section holding the settings, such as <c>builder.Configuration.GetSection("WhyDidYouRender")</c>.
	/// Null is the same as an empty section: it sets nothing.
	/// </param>
	/// <param name="configureOptions">Adjusts the settings after they're read from configuration.</param>
	/// <returns>The same services, for chaining.</returns>
	public static IServiceCollection AddWhyDidYouRender(
		this IServiceCollection services,
		IConfiguration? configuration,
		Action<WhyDidYouRenderConfig> configureOptions
	)
	{
		ArgumentNullException.ThrowIfNull(configureOptions);
		return AddTracking(services, configuration, configureOptions);
	}

	private static IServiceCollection AddTracking(
		IServiceCollection services,
		IConfiguration? configuration,
		Action<WhyDidYouRenderConfig>? configureOptions
	)
	{
		ArgumentNullException.ThrowIfNull(services);

		var options = services.AddOptions<WhyDidYouRenderConfig>();
		if (configuration is not null)
			Bind(options, configuration);
		if (configureOptions is not null)
			options.Configure(configureOptions);

		services.AddLogging();
		// AddMetrics registers one more options validator every time it's called, so only call it once.
		var hasMetrics = services.Any(d => d.ServiceType == typeof(IMeterFactory));
		if (!hasMetrics)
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

	[UnconditionalSuppressMessage(
		"Trimming",
		"IL2026",
		Justification = "Bind has the trimmer keep the settings class's own members, and they only hold simple values, enums and lists of "
			+ "strings. PublishTests binds one of each in a trimmed app."
	)]
	private static void Bind(OptionsBuilder<WhyDidYouRenderConfig> options, IConfiguration configuration) => options.Bind(configuration);
}
