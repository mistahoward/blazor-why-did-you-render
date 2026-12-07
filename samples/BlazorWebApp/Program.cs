using Blazor.WhyDidYouRender.Aspire;
using Blazor.WhyDidYouRender.Extensions;
using Blazor.WhyDidYouRender.Samples.BlazorWebApp.Components;
using Blazor.WhyDidYouRender.Samples.Shared;

var builder = WebApplication.CreateBuilder(args);

// The shared setup of this repository's Aspire dev host: OpenTelemetry, health checks and service discovery.
// MapDefaultEndpoints below and the ServiceDefaults project reference go with it. WhyDidYouRender needs none of them.
// To export its telemetry, your app needs an OpenTelemetry setup, this or its own.
builder.AddServiceDefaults();

builder.Services.AddRazorComponents().AddInteractiveServerComponents().AddInteractiveWebAssemblyComponents();

// One settings section, shared with the WebAssembly half, which reads it from its own wwwroot/appsettings.json.
builder.Services.AddWhyDidYouRender(builder.Configuration.GetSection("WhyDidYouRender"));

// Render metrics (and spans, if OpenTelemetrySpans asks for them) in the Aspire dashboard.
builder.AddWhyDidYouRenderTelemetry();

var app = builder.Build();

if (app.Environment.IsDevelopment())
	app.UseWebAssemblyDebugging();

app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseAntiforgery();
app.MapStaticAssets();
app.MapRazorComponents<App>()
	.AddInteractiveServerRenderMode()
	.AddInteractiveWebAssemblyRenderMode()
	.AddAdditionalAssemblies(typeof(SampleRoutes).Assembly);
app.MapDefaultEndpoints();

app.Run();
