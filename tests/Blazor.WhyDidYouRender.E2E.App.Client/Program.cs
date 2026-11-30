using Blazor.WhyDidYouRender.Configuration;
using Blazor.WhyDidYouRender.Extensions;
using Blazor.WhyDidYouRender.Tracking;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Microsoft.JSInterop;

var builder = WebAssemblyHostBuilder.CreateDefault(args);

builder.Services.AddWhyDidYouRender(config =>
{
	config.Enabled = true;
	config.Output = TrackingOutput.BrowserConsole;
});

// v4 preview, side by side with v3 until the cutover: the /e2e/*/v4-counter scenario uses it.
builder.Services.AddWhyDidYouRenderTracking(config => config.Output = TrackingOutput.Both, configuration: null);

var host = builder.Build();

// v3 setup. The v4 cutover (step 7 of the rebuild) removes the need for this call.
await host.Services.InitializeWasmAsync(host.Services.GetRequiredService<IJSRuntime>());

await host.RunAsync();
