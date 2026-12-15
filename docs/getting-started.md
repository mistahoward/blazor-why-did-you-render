# Getting started

Run this in your project's folder, the one with the `.csproj`. If your Blazor Web App has a `.Client` project, run it in
both folders - the server's and the `.Client` project's:

```bash
dotnet add package Blazor.WhyDidYouRender
```

Whatever your hosting model, it's two things: register WhyDidYouRender with `AddWhyDidYouRender`, and have the
components you want to watch inherit `TrackedComponentBase`. There's nothing to initialize.

## Track a component

```razor
@using Blazor.WhyDidYouRender.Components
@inherits TrackedComponentBase
```

Drop both lines in an `_Imports.razor` and every component in that folder (and below) gets tracked. `TrackedComponentBase` is
a `ComponentBase`, so nothing else about the component changes. Your overrides don't have to call their `base`
methods for tracking to work, either.

With the lines in `_Imports.razor`, a component whose code-behind names another base class, like
`partial class Orders : ComponentBase`, stops compiling (error CS0263). Take the base class off the code-behind, or
change it to `TrackedComponentBase`. If the component needs its own base class, put an `@inherits` for that one in its
`.razor` file, which wins over `_Imports.razor`, and see
[Components that already have a base class](#components-that-already-have-a-base-class).

## Blazor Web App

Register it in the server's `Program.cs`:

```csharp
using Blazor.WhyDidYouRender.Extensions;

builder.Services.AddWhyDidYouRender();
```

Got a `.Client` project (Interactive WebAssembly or Auto)? Register it there too. Those components run in the browser
with their own services:

```csharp
using Blazor.WhyDidYouRender.Extensions;

builder.Services.AddWhyDidYouRender();
```

By default, renders go to `ILogger` and to the user's own browser console. In WebAssembly, `ILogger` already writes to
the browser console, so each render still only shows up there once.

Static SSR renders and prerendered renders happen before there's a browser connection. Those are logged on the server
only, and the browser console picks up at the first interactive render.

## Blazor Server

Same as the server half of a Blazor Web App: `builder.Services.AddWhyDidYouRender();` in `Program.cs`. Each circuit
gets its own session, so each user's browser console only shows that user's renders.

## Standalone WebAssembly

```csharp
using Blazor.WhyDidYouRender.Extensions;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.Services.AddWhyDidYouRender();
```

## MAUI Hybrid

Register it in `MauiProgram.cs`, right next to the `BlazorWebView`:

```csharp
using Blazor.WhyDidYouRender.Extensions;

builder.Services.AddMauiBlazorWebView();
builder.Services.AddBlazorWebViewDeveloperTools();
builder.Logging.AddDebug();

builder.Services.AddWhyDidYouRender();
```

Both outputs are on by default, and in MAUI they end up in two different places. `ILogger` output goes to the
debugger's Output window, thanks to `AddDebug`. The browser console output lives in the WebView's own developer tools,
which `AddBlazorWebViewDeveloperTools` turns on - just press F12 in the app's window.

CI runs the MAUI sample on Windows, and a small MAUI Hybrid test app on Mac Catalyst, built in Release for an Arm64 Mac:
trimmed, and compiled ahead of time with no dynamic code, as iPhone apps are. The same test app runs in an Android 16
emulator (x64), also trimmed and built in Release, and once a week in the iOS 27.2 simulator (Arm64), built the same way as
for the Mac. Nothing runs on a real iPhone, iPad or Android phone.

## Settings

Pass settings in code, read them from configuration, or both. If they disagree, the code wins:

```csharp
using Blazor.WhyDidYouRender.Configuration;
using Blazor.WhyDidYouRender.Extensions;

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

On Server, settings read from configuration follow along when it reloads. In WebAssembly, `builder.Configuration` reads
`wwwroot/appsettings.json`. [Configuration](configuration.md) has every setting.

## Only in development

WhyDidYouRender is a development tool, and its output shows your components' field and parameter values. On Server
those are server memory, so a server outside the Development environment keeps them out of the browser console unless
you set `AllowBrowserConsoleOutsideDevelopment`, and still writes them through `ILogger`.
[Privacy](configuration.md#privacy) says more. To leave it out entirely, only register it where you want it:

```csharp
using Blazor.WhyDidYouRender.Extensions;

if (builder.Environment.IsDevelopment())
    builder.Services.AddWhyDidYouRender();
```

In WebAssembly that's `builder.HostEnvironment.IsDevelopment()`. `TrackedComponentBase` is fine with nothing
registered - it just doesn't track. Or you can keep it registered and switch it off with `"Enabled": false`.

Publishing your app trimmed is fine, and so is WebAssembly with `RunAOTCompilation`. With Native AOT, tracking stays off.
[Trimmed apps and Native AOT](how-it-works.md#trimmed-apps-and-native-aot) has the details.

Want to show the session id that a page's renders are logged under? Don't inject `IRenderTrackingSession`: that throws
where nothing is registered. Ask for it with `GetService`, which returns null there:

```razor
@using Blazor.WhyDidYouRender
@using Microsoft.Extensions.DependencyInjection
@inject IServiceProvider Services

@if (Services.GetService<IRenderTrackingSession>() is { } session)
{
    <p>WhyDidYouRender session @session.Id</p>
}
```

If that component is tracked, swap the `@inject` line for a property marked `[IgnoreState]`, since `@inject` can't take
an attribute:

```razor
@using Blazor.WhyDidYouRender.Attributes

@code {
    [Inject, IgnoreState]
    private IServiceProvider Services { get; set; } = default!;
}
```

Without it, a render that changed nothing is always "can't tell", since the component could show any service it gets
from there. If yours does show one, leave `[IgnoreState]` off.

## Components that already have a base class

Some components have to inherit from a component library's base class (MudBlazor's or Telerik's, say), and those
can't also inherit `TrackedComponentBase`. No worries - they can host a `ComponentRenderTracker` themselves:

```csharp
using Blazor.WhyDidYouRender.Attributes;
using Blazor.WhyDidYouRender.Tracking;
using Microsoft.AspNetCore.Components;

public class OrderGrid : SomeLibraryComponentBase
{
    private readonly ComponentRenderTracker _tracker;

    [Inject, IgnoreState]
    private IServiceProvider Services { get; set; } = default!;

    public OrderGrid() => _tracker = ComponentRenderTracker.Attach(this);

    public override Task SetParametersAsync(ParameterView parameters)
    {
        _tracker.OnSetParameters(parameters, Services);
        return base.SetParametersAsync(parameters);
    }
}
```

`[IgnoreState]` is there because the component only passes `Services` on to the tracker. Without it, a render that
changed nothing is always "can't tell". If yours shows something it gets from there
(`Services.GetRequiredService<Cart>().Count`), leave `[IgnoreState]` off.

Call `_tracker.BeforeStateHasChanged()` right before your own `StateHasChanged()` calls to get them counted, or
`_tracker.BeforeStateHasChangedIntentionally()` for a render you mean to make. Called after, they can miss that render
and land on the next one. If the component or its base class overrides `ShouldRender`, also call
`_tracker.AfterStateHasChanged()` right after `StateHasChanged()`, so a call it says no to isn't counted on a later
render. A hosted tracker can't see event handlers, so a render that only an event asked for gets
"can't tell" when nothing the tracker compares changed.

Expect more "can't tell" here in general. The tracker looks at the library's own fields too, private ones included, and
you can't put `[IgnoreState]` on those. If one holds something that can change in place, like a list, or the library's
class has [a service that counts](how-it-works.md#what-makes-it-say-cant-tell), a render that changed nothing is always
"can't tell". No state-tracking setting gets around that. `TrackInheritedFields = false` stops comparing those fields,
but then every one that could change counts as unseen. You still see what asked for each render, what changed and how
long it took. To get "avoidable" verdicts, move what you show into a child component that inherits `TrackedComponentBase`.

## OpenTelemetry and the Aspire dashboard

[Blazor.WhyDidYouRender.Aspire](https://www.nuget.org/packages/Blazor.WhyDidYouRender.Aspire) sends render metrics to
OpenTelemetry, plus spans if you ask for them:

```csharp
using Blazor.WhyDidYouRender.Aspire;

builder.AddWhyDidYouRenderTelemetry();
```

In WebAssembly or MAUI Hybrid, call `builder.Services.AddWhyDidYouRenderTelemetry()` instead. In WebAssembly, also put
`<MetricsSupport>true</MetricsSupport>` in a `PropertyGroup` in the project file, or .NET can leave the metrics out. The
package's [README](../src/Blazor.WhyDidYouRender.Aspire/README.md#set-it-up) says when.

## Next

- [How it works](how-it-works.md): what the verdicts mean, and what WhyDidYouRender can't see.
- [What it prints](output.md): the reports, word for word.
- [Samples](../samples): a page for each thing it reports.
