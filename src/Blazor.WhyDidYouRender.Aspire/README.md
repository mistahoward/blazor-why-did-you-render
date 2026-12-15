# Blazor.WhyDidYouRender.Aspire

Sends [Blazor.WhyDidYouRender](https://www.nuget.org/packages/Blazor.WhyDidYouRender)'s render metrics, and spans if
you ask for them, to OpenTelemetry: the Aspire dashboard, or any OTLP backend.

## Set it up

```csharp
using Blazor.WhyDidYouRender.Aspire;

builder.AddWhyDidYouRenderTelemetry();
```

In a Blazor Web App or Blazor Server app, call it on the `WebApplicationBuilder`. In WebAssembly or MAUI Hybrid, call
`builder.Services.AddWhyDidYouRenderTelemetry()` instead. It:

- adds WhyDidYouRender, if the app hasn't already;
- turns on WhyDidYouRender's OpenTelemetry output, and keeps it on no matter what `Output` is set to elsewhere;
- adds WhyDidYouRender's activity source and meter to the tracing and metrics the app sets up with
  `services.AddOpenTelemetry()`, as the Aspire service defaults do.

In WebAssembly, also put `<MetricsSupport>true</MetricsSupport>` in a `PropertyGroup` in the project file (the `.Client`
project's, in a Blazor Web App). .NET leaves metrics out of WebAssembly apps by default, to make them smaller, so without
it you get none, and nothing tells you why. On .NET 10 that's every build. On .NET 8 and 9 it's only a published, trimmed
app, so it looks fine until you publish. Spans don't need it.

Configure WhyDidYouRender itself with `AddWhyDidYouRender`, before or after:

```csharp
using Blazor.WhyDidYouRender.Aspire;
using Blazor.WhyDidYouRender.Configuration;
using Blazor.WhyDidYouRender.Extensions;

builder.Services.AddWhyDidYouRender(config => config.OpenTelemetrySpans = TelemetrySpans.Avoidable);
builder.AddWhyDidYouRenderTelemetry();
```

## What you get

| Name | What it is |
| --- | --- |
| `blazor.whydidyourender.renders` | A counter of renders, tagged with the component, what asked for the render and the verdict. |
| `blazor.whydidyourender.render.duration` | How long each render took, in seconds. |
| `blazor.whydidyourender.warnings` | A counter of warnings, such as `StateHasChanged` called from a background thread. |
| `WhyDidYouRender.Render` spans | One per render, only when `OpenTelemetrySpans` is `Avoidable` or `All`. |

The meter and the activity source are both called `Blazor.WhyDidYouRender`. On the Aspire dashboard's Metrics page, pick
the app and then that meter. The warnings counter joins the list after the first warning:

![The Aspire dashboard's Metrics page for the samples-web resource, with the Blazor.WhyDidYouRender meter open. It lists blazor.whydidyourender.render.duration and blazor.whydidyourender.renders.](https://raw.githubusercontent.com/mistahoward/blazor-why-did-you-render/main/docs/images/aspire-dashboard.png)

## Your own OpenTelemetry setup

If the app builds its tracer or meter provider itself, it needs the OpenTelemetry SDK and an exporter, which this package
doesn't bring. For OTLP:

```bash
dotnet add package OpenTelemetry
dotnet add package OpenTelemetry.Exporter.OpenTelemetryProtocol
```

Turn on WhyDidYouRender's OpenTelemetry output, and add WhyDidYouRender to the provider:

```csharp
using Blazor.WhyDidYouRender.Aspire;
using Blazor.WhyDidYouRender.Configuration;
using Blazor.WhyDidYouRender.Extensions;
using OpenTelemetry;
using OpenTelemetry.Metrics;

builder.Services.AddWhyDidYouRender(config => config.Output |= TrackingOutput.OpenTelemetry);

using var meterProvider = Sdk.CreateMeterProviderBuilder()
    .AddWhyDidYouRenderInstrumentation()
    .AddOtlpExporter()
    .Build();
```

Nothing is recorded unless `Output` includes `OpenTelemetry`. `AddWhyDidYouRenderInstrumentation()` works on a
`TracerProviderBuilder` the same way, and spans also need `OpenTelemetrySpans` set to `Avoidable` or `All`.

## More

- [What WhyDidYouRender prints](https://github.com/mistahoward/blazor-why-did-you-render/blob/main/docs/output.md)
- [Migrating from 3.x](https://github.com/mistahoward/blazor-why-did-you-render/blob/main/docs/migrating-to-v4.md#addwhydidyourenderaspire),
  where `AddWhyDidYouRenderAspire` came from
