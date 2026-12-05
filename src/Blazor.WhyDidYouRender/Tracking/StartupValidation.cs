using Blazor.WhyDidYouRender.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Blazor.WhyDidYouRender.Tracking;

/// <summary>
/// Stops a hosted app (Server, a Blazor Web App) from starting with a configuration that can't mean anything,
/// with a message saying what's wrong. With tracking switched off, a setting nobody is using can't stop the app:
/// <see cref="WhyDidYouRenderOptionsHolder"/> logs it as a warning instead. Hosts that don't run hosted services
/// (WebAssembly, MAUI) never call it; there, the holder logs the error and switches tracking off.
/// </summary>
internal sealed class StartupValidation(IOptionsMonitor<WhyDidYouRenderConfig> monitor, IServiceProvider services) : IHostedService
{
	public Task StartAsync(CancellationToken cancellationToken)
	{
		var config = monitor.CurrentValue;
		var validation = WhyDidYouRenderConfigValidator.Validate(config);
		if (validation.IsValid)
			return Task.CompletedTask;
		if (config.Enabled)
			throw new OptionsValidationException(Options.DefaultName, typeof(WhyDidYouRenderConfig), validation.Errors);

		// The holder warns about them as it's created, so it's created now: at startup, and only once.
		services.GetRequiredService<WhyDidYouRenderOptionsHolder>();
		return Task.CompletedTask;
	}

	public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
