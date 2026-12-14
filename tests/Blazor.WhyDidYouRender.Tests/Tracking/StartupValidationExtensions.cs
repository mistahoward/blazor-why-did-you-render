using Blazor.WhyDidYouRender.Tracking;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Blazor.WhyDidYouRender.Tests.Tracking;

internal static class StartupValidationExtensions
{
	/// <summary>The library's own startup check, for a test to run as a server's host does when it starts.</summary>
	public static IHostedService GetStartupValidation(this IServiceProvider services) =>
		services.GetServices<IHostedService>().OfType<StartupValidation>().Single();
}
