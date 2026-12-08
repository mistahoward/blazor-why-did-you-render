using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.Metrics.Testing;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

internal static class MeterFactoryProviderExtensions
{
	public static System.Diagnostics.Metrics.IMeterFactory MeterFactory(this ServiceProvider provider) =>
		provider.GetRequiredService<System.Diagnostics.Metrics.IMeterFactory>();

	/// <summary>Collects what one of the library's instruments records on meters from this factory.</summary>
	public static MetricCollector<T> Collect<T>(this System.Diagnostics.Metrics.IMeterFactory meterFactory, string instrument)
		where T : struct => new(meterFactory, WhyDidYouRenderTelemetry.MeterName, instrument);
}
