using Blazor.WhyDidYouRender.Configuration;
using Blazor.WhyDidYouRender.Extensions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Blazor.WhyDidYouRender.Aspire;

/// <summary>3.x's entry point to this package, kept so 3.x code still compiles. Removed in 5.0.</summary>
public static class AspireExtensions
{
	/// <summary>
	/// Still works in 4.0: adds WhyDidYouRender with OpenTelemetry output and a span for every render, as it did in
	/// 3.x, unless the app's settings say otherwise. Use
	/// <see cref="WhyDidYouRenderTelemetryExtensions.AddWhyDidYouRenderTelemetry(IServiceCollection)"/> instead, where
	/// spans are opt-in.
	/// </summary>
	/// <param name="services">The app's services.</param>
	/// <param name="configure">Optional further settings.</param>
	/// <returns>The same services, for chaining.</returns>
	[Obsolete(
		ObsoleteMessages.AddWhyDidYouRenderAspire,
		DiagnosticId = ObsoleteMessages.DiagnosticId,
		UrlFormat = ObsoleteMessages.UrlFormat
	)]
	public static IServiceCollection AddWhyDidYouRenderAspire(
		this IServiceCollection services,
		Action<WhyDidYouRenderConfig>? configure = null
	)
	{
		ArgumentNullException.ThrowIfNull(services);

		// 3.x's default. It goes first, so that it never replaces a setting the app made, even one made before this call.
		services.Insert(
			0,
			ServiceDescriptor.Singleton<IConfigureOptions<WhyDidYouRenderConfig>>(
				new ConfigureOptions<WhyDidYouRenderConfig>(config => config.OpenTelemetrySpans = TelemetrySpans.All)
			)
		);
		if (configure is not null)
			services.AddWhyDidYouRender(configure);
		return services.AddWhyDidYouRenderTelemetry();
	}
}
