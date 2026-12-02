# Getting started

```bash
dotnet add package Blazor.WhyDidYouRender
```

Two things on every hosting model: register WhyDidYouRender with `AddWhyDidYouRender`, and have the components you
want to watch inherit `TrackedComponentBase`. There's nothing to initialize.

## Track a component

```razor
@inherits TrackedComponentBase
```

Put it in an `_Imports.razor` to track every component in that folder and below. `TrackedComponentBase` is a
`ComponentBase`, so nothing else about the component changes. Overrides don't have to call their `base` methods for
tracking to work.

## Blazor Web App

Register it in the server's `Program.cs`:

```csharp
using Blazor.WhyDidYouRender.Extensions;

builder.Services.AddWhyDidYouRender();
```

If the app has a `.Client` project (Interactive WebAssembly or Auto), register it there too, because those components
run in the browser with their own services:

```csharp
using Blazor.WhyDidYouRender.Extensions;

builder.Services.AddWhyDidYouRender();
```

By default, renders go to `ILogger` and to the user's own browser console. In WebAssembly, `ILogger` already writes to
the browser console, so each render shows there once.

Static SSR renders and prerendered renders happen before there's a browser connection. They're logged on the server
only, and the browser console starts with the first interactive render.

## Blazor Server

The same as the server half of a Blazor Web App: `builder.Services.AddWhyDidYouRender();` in `Program.cs`. Each
circuit gets its own session, so each user's browser console shows only that user's renders.

## Standalone WebAssembly

```csharp
using Blazor.WhyDidYouRender.Extensions;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.Services.AddWhyDidYouRender();
```

## MAUI Hybrid

Register it in `MauiProgram.cs`, next to the `BlazorWebView`:

```csharp
using Blazor.WhyDidYouRender.Extensions;

builder.Services.AddMauiBlazorWebView();
builder.Services.AddBlazorWebViewDeveloperTools();
builder.Logging.AddDebug();

builder.Services.AddWhyDidYouRender();
```

Both outputs are on by default, and in MAUI they go to different places. `ILogger` output goes to the debugger's
Output window, thanks to `AddDebug`. The browser console output is in the WebView's own developer tools, which
`AddBlazorWebViewDeveloperTools` turns on: press F12 in the app's window.

## Settings

Pass settings in code, read them from configuration, or both. What the code sets wins:

```csharp
builder.Services.AddWhyDidYouRender(builder.Configuration.GetSection("WhyDidYouRender"), config =>
{
    config.Verbosity = TrackingVerbosity.Verbose;
});
```

```json
{
  "WhyDidYouRender": {
    "Output": "Console, BrowserConsole",
    "ExcludeComponents": ["*Layout", "NavMenu"]
  }
}
```

On Server, settings read from configuration follow it when it reloads. In WebAssembly, `builder.Configuration` reads
`wwwroot/appsettings.json`. [Configuration](configuration.md) lists every setting.

## Only in development

WhyDidYouRender is a development tool. Register it only where you want it:

```csharp
if (builder.Environment.IsDevelopment())
    builder.Services.AddWhyDidYouRender();
```

In WebAssembly that's `builder.HostEnvironment.IsDevelopment()`. `TrackedComponentBase` works with nothing
registered: it simply doesn't track. Or keep it registered and switch it off with `"Enabled": false`.

## Components that already have a base class

A component that has to inherit from a component library's base class (MudBlazor's or Telerik's, say) can't also
inherit `TrackedComponentBase`. It can host a `ComponentRenderTracker` itself:

```csharp
public class OrderGrid : SomeLibraryComponentBase
{
    private readonly ComponentRenderTracker _tracker;

    [Inject]
    private IServiceProvider Services { get; set; } = default!;

    public OrderGrid() => _tracker = ComponentRenderTracker.Attach(this);

    public override Task SetParametersAsync(ParameterView parameters)
    {
        _tracker.OnSetParameters(parameters, Services);
        return base.SetParametersAsync(parameters);
    }
}
```

Call `_tracker.OnStateHasChanged()` just before your own `StateHasChanged()` calls to have them counted, and
`_tracker.OnStateHasChangedIntentionally()` for a render you mean to make. A hosted tracker can't see event handlers,
so a render after an event is reported as "can't tell", never as avoidable.

## OpenTelemetry and the Aspire dashboard

[Blazor.WhyDidYouRender.Aspire](https://www.nuget.org/packages/Blazor.WhyDidYouRender.Aspire) sends render metrics,
and spans if you ask for them, to OpenTelemetry:

```csharp
builder.AddWhyDidYouRenderTelemetry();
```

Its [README](../src/Blazor.WhyDidYouRender.Aspire/README.md) has the details.

## Next

- [How it works](how-it-works.md): what the verdicts mean, and what WhyDidYouRender can't see.
- [What it prints](output.md): the reports, word for word.
- [Samples](../samples): a page for each thing it reports.
