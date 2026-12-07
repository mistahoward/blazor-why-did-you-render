using Blazor.WhyDidYouRender.Configuration;
using Blazor.WhyDidYouRender.E2E.App.Client.Scenarios;
using Blazor.WhyDidYouRender.Extensions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

var builder = WebAssemblyHostBuilder.CreateDefault(args);

// The same settings as the server. In WebAssembly ILogger already writes to the browser console, so the
// library sends each render there once.
builder.Services.AddWhyDidYouRender(config => config.Output = TrackingOutput.Both);

// Settings belong to the page here, not to every user as on Server, so a test can ask for Minimal in the address.
builder
	.Services.AddOptions<WhyDidYouRenderConfig>()
	.Configure<NavigationManager>(
		(config, navigation) =>
		{
			if (navigation.Uri.EndsWith("?verbosity=Minimal", StringComparison.Ordinal))
				config.Verbosity = TrackingVerbosity.Minimal;
		}
	);
builder.Services.AddScoped<Cart>();

await builder.Build().RunAsync();
