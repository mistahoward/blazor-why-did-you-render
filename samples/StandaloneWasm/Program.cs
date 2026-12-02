using Blazor.WhyDidYouRender.Extensions;
using Blazor.WhyDidYouRender.Samples.Shared;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<SampleRoutes>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

// Settings from wwwroot/appsettings.json. In WebAssembly, ILogger already writes to the browser console, so each
// render shows there once.
builder.Services.AddWhyDidYouRender(builder.Configuration.GetSection("WhyDidYouRender"));

await builder.Build().RunAsync();
