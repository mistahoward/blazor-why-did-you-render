using Blazor.WhyDidYouRender.Extensions;
using Blazor.WhyDidYouRender.Samples.Shared;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<SampleRoutes>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

// The default settings. In WebAssembly, ILogger already writes to the browser console, so each render shows there once.
builder.Services.AddWhyDidYouRender();

await builder.Build().RunAsync();
