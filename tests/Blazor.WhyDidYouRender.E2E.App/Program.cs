using Blazor.WhyDidYouRender.Configuration;
using Blazor.WhyDidYouRender.E2E.App.Components;
using Blazor.WhyDidYouRender.Extensions;
using Blazor.WhyDidYouRender.Tracking;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents().AddInteractiveServerComponents().AddInteractiveWebAssemblyComponents();

// v3 setup. Server output stays on the console: v3's browser output on Server sends every circuit's
// events to the last browser that connected, which the v4 rebuild fixes.
builder.Services.AddWhyDidYouRender(config =>
{
	config.Enabled = true;
	config.Output = TrackingOutput.Console;
});

// v4 preview, side by side with v3 until the cutover: the /e2e/*/v4-counter scenario uses it.
builder.Services.AddWhyDidYouRenderTracking(config => config.Output = TrackingOutput.Both, configuration: null);

var app = builder.Build();

if (app.Environment.IsDevelopment())
	app.UseWebAssemblyDebugging();

// No HTTPS redirection: the tests run on plain HTTP, and the redirect middleware warns when there's no HTTPS port.
app.UseAntiforgery();
app.MapStaticAssets();
app.MapRazorComponents<App>()
	.AddInteractiveServerRenderMode()
	.AddInteractiveWebAssemblyRenderMode()
	.AddAdditionalAssemblies(typeof(Blazor.WhyDidYouRender.E2E.App.Client._Imports).Assembly);

// v3 setup. The v4 cutover removes the need for this call.
app.Services.InitializeSSRServices();

app.Run();

/// <summary>Entry point, public so the E2E tests' WebApplicationFactory can host the app.</summary>
public partial class Program;
