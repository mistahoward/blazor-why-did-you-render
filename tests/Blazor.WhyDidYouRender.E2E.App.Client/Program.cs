using Blazor.WhyDidYouRender.Configuration;
using Blazor.WhyDidYouRender.Extensions;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

var builder = WebAssemblyHostBuilder.CreateDefault(args);

// The same settings as the server. In WebAssembly ILogger already writes to the browser console, so the
// library sends each render there once.
builder.Services.AddWhyDidYouRender(config => config.Output = TrackingOutput.Both);

await builder.Build().RunAsync();
