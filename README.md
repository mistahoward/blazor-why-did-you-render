# Blazor.WhyDidYouRender

[![ko-fi](https://ko-fi.com/img/githubbutton_sm.svg)](https://ko-fi.com/S6S3XYOL5)
[![NuGet](https://img.shields.io/nuget/v/Blazor.WhyDidYouRender)](https://www.nuget.org/packages/Blazor.WhyDidYouRender)
[![License: LGPL v3](https://img.shields.io/badge/License-LGPL%20v3-blue.svg)](https://www.gnu.org/licenses/lgpl-3.0)

Tells you why a Blazor component rendered, and whether it needed to. It's
[why-did-you-render](https://github.com/welldone-software/why-did-you-render) for Blazor: Blazor Server, WebAssembly,
static SSR and MAUI Hybrid.

Every render of a tracked component gets one report: a verdict, what changed, and what asked for the render.

```text
▶ [WhyDidYouRender] Counter render #2 necessary (0.1 ms)
    _currentCount changed
    Asked for by: event: IncrementCount
    ┌─────────┬───────┬───────────────┬────────┬───────┬──────┐
    │ (index) │ kind  │ name          │ before │ after │ note │
    ├─────────┼───────┼───────────────┼────────┼───────┼──────┤
    │ 0       │ state │ _currentCount │ 0      │ 1     │      │
    └─────────┴───────┴───────────────┴────────┴───────┴──────┘
    session 1a2b3c4d · Server
```

The verdict is `first render`, `necessary`, `avoidable` or `can't tell`. A render is only called avoidable when
WhyDidYouRender could see everything that might have changed. When it can't, it says so and names what it couldn't
see into.

## Install

```bash
dotnet add package Blazor.WhyDidYouRender
```

## Set it up

Register it with your services. In a Blazor Web App that uses WebAssembly, do this in both `Program.cs` files, the
server's and the `.Client` project's:

```csharp
using Blazor.WhyDidYouRender.Extensions;

builder.Services.AddWhyDidYouRender();
```

Then have the components you want to watch inherit `TrackedComponentBase` instead of `ComponentBase`:

```razor
@inherits TrackedComponentBase
```

Put that line in an `_Imports.razor` to track every component in a folder. That's the whole setup. Open the
browser's developer tools and look at the console.

## Read more

- [Getting started](https://github.com/mistahoward/blazor-why-did-you-render/blob/main/docs/getting-started.md): each
  hosting model, MAUI Hybrid, components that already inherit another base class, and turning it off outside
  development.
- [How it works](https://github.com/mistahoward/blazor-why-did-you-render/blob/main/docs/how-it-works.md): what it
  tracks, how it decides a verdict, and what it can't see.
- [Configuration](https://github.com/mistahoward/blazor-why-did-you-render/blob/main/docs/configuration.md): every
  setting and attribute.
- [What it prints](https://github.com/mistahoward/blazor-why-did-you-render/blob/main/docs/output.md): the browser
  console, `ILogger` and OpenTelemetry.
- [OpenTelemetry and Aspire](https://www.nuget.org/packages/Blazor.WhyDidYouRender.Aspire): one call sends render
  metrics to the Aspire dashboard or any OTLP backend.
- [Samples](https://github.com/mistahoward/blazor-why-did-you-render/tree/main/samples): a Blazor Web App, standalone
  WebAssembly and MAUI Hybrid, with a page for each thing it reports.

## Upgrading from 3.x

4.0 is a rebuild. Most apps delete their `Initialize...` calls and are done. The
[migration guide](https://github.com/mistahoward/blazor-why-did-you-render/blob/main/docs/migrating-to-v4.md) covers
everything else. The 3.x docs are at
[v3.3.1](https://github.com/mistahoward/blazor-why-did-you-render/tree/v3.3.1).

## Contributing

See [CONTRIBUTING.md](https://github.com/mistahoward/blazor-why-did-you-render/blob/main/CONTRIBUTING.md).

## License

[LGPL-3.0-or-later](https://github.com/mistahoward/blazor-why-did-you-render/blob/main/LICENSE).
