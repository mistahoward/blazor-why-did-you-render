var builder = DistributedApplication.CreateBuilder(args);

// The Blazor Web App sample, with WhyDidYouRender's telemetry on. Open the dashboard's Metrics page for
// blazor.whydidyourender.renders, and Traces for a span per avoidable render.
builder
	.AddProject<Projects.Blazor_WhyDidYouRender_Samples_BlazorWebApp>("samples-web")
	.WithEnvironment("WhyDidYouRender__OpenTelemetrySpans", "Avoidable");

builder.Build().Run();
