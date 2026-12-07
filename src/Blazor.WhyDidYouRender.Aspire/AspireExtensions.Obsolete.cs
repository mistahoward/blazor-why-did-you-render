using Blazor.WhyDidYouRender.Configuration;
using Blazor.WhyDidYouRender.Extensions;
using Microsoft.Extensions.DependencyInjection;

namespace Blazor.WhyDidYouRender.Aspire;

/// <summary>3.x's entry point to this package, kept so 3.x code still compiles. Removed in 5.0.</summary>
public static class AspireExtensions
{
	/// <summary>
	/// Still works in 4.0: adds WhyDidYouRender with OpenTelemetry output and a span for every render, as it did in
	/// 3.x. Use <see cref="WhyDidYouRenderTelemetryExtensions.AddWhyDidYouRenderTelemetry(IServiceCollection)"/> instead,
	/// where spans are opt-in.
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

		services.AddWhyDidYouRender(config =>
		{
			config.OpenTelemetrySpans = TelemetrySpans.All;
			configure?.Invoke(config);
		});
		return services.AddWhyDidYouRenderTelemetry();
	}
}
