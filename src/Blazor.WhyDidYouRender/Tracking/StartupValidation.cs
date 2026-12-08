using Blazor.WhyDidYouRender.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Blazor.WhyDidYouRender.Tracking;

/// <summary>
/// Checks the settings when a hosted app (Server, a Blazor Web App) starts. A configuration that can't mean anything
/// stops the app with a message saying what's wrong, unless tracking is switched off: then a setting nobody is using
/// is only a warning. One that can't be read (a typo in an enum's name, say) always stops it, with the exception that
/// reading it threw: there's no telling whether tracking is on. Otherwise it creates
/// <see cref="WhyDidYouRenderOptionsHolder"/>, which logs the warnings, so they appear at startup instead of at the first
/// tracked render. Hosts that don't run hosted services (WebAssembly, MAUI) never call it; there, the holder does all of
/// it at the first tracked render.
/// </summary>
/// <remarks>Like the holder, it never creates an <c>IOptionsMonitor</c>: the holder's remarks say why.</remarks>
internal sealed class StartupValidation(IOptionsFactory<WhyDidYouRenderConfig> factory, IServiceProvider services) : IHostedService
{
	public Task StartAsync(CancellationToken cancellationToken)
	{
		var config = factory.Create(Options.DefaultName);
		var validation = WhyDidYouRenderConfigValidator.Validate(config);
		if (!validation.IsValid && config.Enabled)
			throw new OptionsValidationException(Options.DefaultName, typeof(WhyDidYouRenderConfig), validation.Errors);

		services.GetRequiredService<WhyDidYouRenderOptionsHolder>();
		return Task.CompletedTask;
	}

	public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
