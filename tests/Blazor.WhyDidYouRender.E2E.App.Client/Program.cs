using Blazor.WhyDidYouRender.Configuration;
using Blazor.WhyDidYouRender.Extensions;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Microsoft.JSInterop;

var builder = WebAssemblyHostBuilder.CreateDefault(args);

builder.Services.AddWhyDidYouRender(config =>
{
	config.Enabled = true;
	config.Output = TrackingOutput.BrowserConsole;
});

var host = builder.Build();

// v3 setup. The v4 cutover (step 7 of the rebuild) removes the need for this call.
await host.Services.InitializeWasmAsync(host.Services.GetRequiredService<IJSRuntime>());

await host.RunAsync();
