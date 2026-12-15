# Samples

Every page lives in [`Shared`](Shared), a Razor class library. Each page says what to look for in the browser console.
The hosts add only their startup and point their router at it. The E2E tests' scenarios don't go here: they live in
[`tests/Blazor.WhyDidYouRender.E2E.App.Client`](../tests/Blazor.WhyDidYouRender.E2E.App.Client).

| Sample | What it is | Run it |
| --- | --- | --- |
| [`BlazorWebApp`](BlazorWebApp) | A Blazor Web App. Pages run on the server; add `?mode=wasm` to the address to run them in WebAssembly. | `dotnet run --project samples\BlazorWebApp` |
| [`StandaloneWasm`](StandaloneWasm) | A standalone WebAssembly app, with no server. | `dotnet run --project samples\StandaloneWasm` |
| [`MauiHybrid`](MauiHybrid) | The same pages in a MAUI `BlazorWebView`, on Windows. | `dotnet run --project samples\MauiHybrid` |

Run them from the repository root, in Command Prompt. Open the page, then the browser's developer tools (F12), and
look at the console.

## The pages

- **Counter:** a necessary render next to an avoidable one.
- **A parent re-renders its children:** an immutable parameter (avoidable), a mutable one (can't tell), and a child
  that overrides `ShouldRender`.
- **A parameter set once ([#13](https://github.com/mistahoward/blazor-why-did-you-render/issues/13)):** why a child
  re-renders when its parent does, even though the parameter never changes.
- **What the tracker can see:** a plain list, a list marked `[TrackState(TrackCollectionContents = true)]`, and a record.
- **State changed after a render ([#8](https://github.com/mistahoward/blazor-why-did-you-render/issues/8)).**
- **A timer ([#10](https://github.com/mistahoward/blazor-why-did-you-render/issues/10)):** renders a timer
  asks for through `InvokeAsync`.
- **Intentional renders ([#2](https://github.com/mistahoward/blazor-why-did-you-render/issues/2)):**
  `StateHasChangedIntentionally()`.
- **StateHasChanged from another thread ([#6](https://github.com/mistahoward/blazor-why-did-you-render/issues/6)):** the
  warning, and the fix.
- **Several StateHasChanged calls, one render:** how Blazor folds the calls in one event handler into one render.
- **Frequent renders:** a stopwatch that renders often enough to be flagged.
- **Two-way binding:** a text box that sets its own parameter before it tells its parent.
- **An injected service:** why it makes a render "can't tell", and when `[Inject, IgnoreState]` is the way out.
- **A component with its own base class:** one that can't inherit `TrackedComponentBase` and hosts its own tracker.

## The MAUI sample

It needs the MAUI workload, installed once. Chocolatey has no package for workloads, so it's a `dotnet` command. Run it
in a normal prompt, without `sudo`. If it needs admin rights, Windows asks:

```cmd
dotnet workload install maui
```

Run it from the repository root, so it installs for the 10.0.1xx SDK that `global.json` picks; if you installed MAUI for
a newer SDK band, run it again.

`dotnet run` is all it takes to start it, no Visual Studio needed. To see the `ILogger` output too, run it under the
debugger in Visual Studio 2026 (older versions can't build .NET 10 apps) and look at the Output window. The browser
console output is in the WebView's own developer tools: press F12 in the app's window.

It's not in `Blazor.WhyDidYouRender.sln`, so building the solution doesn't need the workload. Whenever the library, the
shared pages or the sample change, CI builds it on Windows, starts it, opens every page and checks the browser console
output, with [`tests/Blazor.WhyDidYouRender.MauiTests`](../tests/Blazor.WhyDidYouRender.MauiTests). It doesn't check the
`ILogger` output, which needs a debugger. The sample only runs on Windows. On Mac Catalyst, in the iOS simulator and
in an Android emulator, CI runs a small test app instead,
[`tests/Blazor.WhyDidYouRender.MauiApp`](../tests/Blazor.WhyDidYouRender.MauiApp). Nothing runs on a real phone.

## Telemetry in the Aspire dashboard

The dev host runs the Blazor Web App sample with telemetry on:

```cmd
dotnet run --project Blazor.WhyDidYouRender.DevHost.AppHost
```

It serves the dashboard over HTTPS. If it warns that there's no trusted development certificate, trust .NET's
own development certificate once:

```cmd
dotnet dev-certs https --trust
```

Open the dashboard link it prints. **Metrics** has `blazor.whydidyourender.renders` and its render-time histogram for
`samples-web`. **Traces** has a span for every avoidable render.
