using Blazor.WhyDidYouRender.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Blazor.WhyDidYouRender.Tracking;

/// <summary>
/// Stops a hosted app (Server, a Blazor Web App) from starting with a configuration that can't mean anything,
/// with a message saying what's wrong. Hosts that don't run hosted services (WebAssembly, MAUI) never call it;
/// there, <see cref="WhyDidYouRenderOptionsHolder"/> logs the error and switches tracking off instead.
/// </summary>
internal sealed class StartupValidation(IOptionsMonitor<WhyDidYouRenderConfig> monitor) : IHostedService
{
	public Task StartAsync(CancellationToken cancellationToken)
	{
		var validation = WhyDidYouRenderConfigValidator.Validate(monitor.CurrentValue);
		return validation.IsValid
			? Task.CompletedTask
			: throw new OptionsValidationException(Options.DefaultName, typeof(WhyDidYouRenderConfig), validation.Errors);
	}

	public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
