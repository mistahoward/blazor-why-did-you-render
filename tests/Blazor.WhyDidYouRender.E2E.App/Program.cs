using Blazor.WhyDidYouRender.Configuration;
using Blazor.WhyDidYouRender.E2E.App.Client.Scenarios;
using Blazor.WhyDidYouRender.E2E.App.Components;
using Blazor.WhyDidYouRender.Extensions;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents().AddInteractiveServerComponents().AddInteractiveWebAssemblyComponents();

// Both outputs: the tests read the server log and each browser's console. CI also runs a published build in
// Production, where a server keeps the browser console off unless it's allowed.
builder.Services.AddWhyDidYouRender(config =>
{
	config.Output = TrackingOutput.Both;
	config.AllowBrowserConsoleOutsideDevelopment = true;
});

builder.Services.AddScoped<Cart>();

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

app.Run();

/// <summary>Entry point, public so the E2E tests' WebApplicationFactory can host the app.</summary>
public partial class Program;
