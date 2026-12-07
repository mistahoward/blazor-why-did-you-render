using Blazor.WhyDidYouRender.Extensions;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using TrackedPages;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.Services.AddWhyDidYouRender();
await builder.Build().RunAsync();
