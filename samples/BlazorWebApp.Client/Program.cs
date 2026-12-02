using Blazor.WhyDidYouRender.Extensions;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

var builder = WebAssemblyHostBuilder.CreateDefault(args);

// The same settings section as the server's appsettings.json, read here from wwwroot/appsettings.json.
builder.Services.AddWhyDidYouRender(builder.Configuration.GetSection("WhyDidYouRender"));

await builder.Build().RunAsync();
