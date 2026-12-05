-   **A server outside Development no longer sends component values to the browser console.** On Interactive
    Server, the browser console showed fields and parameters from server memory to every user of the app. Outside the
    Development environment, an ASP.NET Core app now leaves the browser console out and logs once (event id 1106) that
    it did. `ILogger` and OpenTelemetry still get every render, and WebAssembly and MAUI Hybrid are unchanged. To have
    the browser console on a server anyway, set the new `AllowBrowserConsoleOutsideDevelopment` setting, and mark fields
    users mustn't see with `[IgnoreState]` first.
