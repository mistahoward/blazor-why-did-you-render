# Blazor.WhyDidYouRender

[![ko-fi](https://ko-fi.com/img/githubbutton_sm.svg)](https://ko-fi.com/S6S3XYOL5)
[![NuGet](https://img.shields.io/nuget/v/Blazor.WhyDidYouRender)](https://www.nuget.org/packages/Blazor.WhyDidYouRender)
[![License: LGPL v3](https://img.shields.io/badge/License-LGPL%20v3-blue.svg)](https://www.gnu.org/licenses/lgpl-3.0)

This tells you why a Blazor component rendered, and whether it even needed to. It's
[why-did-you-render](https://github.com/welldone-software/why-did-you-render) for Blazor, and it works on Blazor
Server, WebAssembly, static SSR and MAUI Hybrid.

Every render of a tracked component gets one report - a verdict, what changed, and what asked for the render:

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

Here it is in a real browser console, with an avoidable render right under a necessary one:

![Chrome's console with two open reports. Counter render #4 is necessary: _count changed from 1 to 2, asked for by the Increment event. Counter render #5 is avoidable: nothing it tracks changed, and a tip says to only call StateHasChanged when something changed.](https://raw.githubusercontent.com/mistahoward/blazor-why-did-you-render/main/docs/images/browser-console.png)

The verdict is `first render`, `necessary`, `avoidable` or `can't tell`. It only calls a render avoidable when it
could see everything in the component that might have changed. When it can't, it says so and names what it couldn't see
into, instead of guessing.

## Install

Run this in your project's folder, the one with the `.csproj`. If your Blazor Web App has a `.Client` project, run it in
both folders - the server's and the `.Client` project's:

```bash
dotnet add package Blazor.WhyDidYouRender
```

## Set it up

Register it with your services. If you've got a Blazor Web App that uses WebAssembly, do this in both `Program.cs`
files - the server's and the `.Client` project's:

```csharp
using Blazor.WhyDidYouRender.Extensions;

builder.Services.AddWhyDidYouRender();
```

Then have the components you want to watch inherit `TrackedComponentBase` instead of `ComponentBase`:

```razor
@using Blazor.WhyDidYouRender.Components
@inherits TrackedComponentBase
```

Want a whole folder tracked? Put those two lines in an `_Imports.razor`. And that's it, that's the whole setup. Open your
browser's developer tools and check the console.

The console shows your components' field and parameter values. On Server those live in server memory, so a server
outside the Development environment keeps the browser console quiet unless you set
[`AllowBrowserConsoleOutsideDevelopment`](https://github.com/mistahoward/blazor-why-did-you-render/blob/main/docs/configuration.md#privacy).
`ILogger` output carries on either way.

## Read more

- [Getting started](https://github.com/mistahoward/blazor-why-did-you-render/blob/main/docs/getting-started.md): each
  hosting model, MAUI Hybrid, components that already inherit some other base class, and turning it off outside
  development.
- [How it works](https://github.com/mistahoward/blazor-why-did-you-render/blob/main/docs/how-it-works.md): what it
  tracks, how it lands on a verdict, and what it can't see.
- [Configuration](https://github.com/mistahoward/blazor-why-did-you-render/blob/main/docs/configuration.md): every
  setting and attribute.
- [What it prints](https://github.com/mistahoward/blazor-why-did-you-render/blob/main/docs/output.md): the browser
  console, `ILogger` and OpenTelemetry.
- [OpenTelemetry and Aspire](https://www.nuget.org/packages/Blazor.WhyDidYouRender.Aspire): one call and your render
  metrics show up in the Aspire dashboard or any OTLP backend.
- [Samples](https://github.com/mistahoward/blazor-why-did-you-render/tree/main/samples): a Blazor Web App, standalone
  WebAssembly and MAUI Hybrid, with a page for each thing it reports.

## Upgrading from 3.x

4.0 is a rebuild, but for most apps upgrading is pretty much "delete your `Initialize...` calls" and you're done.
The [migration guide](https://github.com/mistahoward/blazor-why-did-you-render/blob/main/docs/migrating-to-v4.md)
covers everything else. The 3.x docs still live at
[v3.3.1](https://github.com/mistahoward/blazor-why-did-you-render/tree/v3.3.1).

## Contributing

Check out [CONTRIBUTING.md](https://github.com/mistahoward/blazor-why-did-you-render/blob/main/CONTRIBUTING.md).

## License

[LGPL-3.0-or-later](https://github.com/mistahoward/blazor-why-did-you-render/blob/main/LICENSE).
