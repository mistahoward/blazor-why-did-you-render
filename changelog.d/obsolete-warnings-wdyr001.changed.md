-   **The 3.x leftovers warn as `WDYR001`, so you can silence just those.** Everything 4.0 keeps only so 3.x code
    compiles, in both packages, now warns under `WDYR001` instead of the general `CS0618`. If your project treats
    warnings as errors, add `<NoWarn>$(NoWarn);WDYR001</NoWarn>` while you migrate, or
    `<WarningsNotAsErrors>$(WarningsNotAsErrors);WDYR001</WarningsNotAsErrors>` to keep seeing them. An existing
    `#pragma warning disable CS0618` or `<NoWarn>CS0618</NoWarn>` no longer covers these warnings: switch it to
    `WDYR001`. `RenderTrackerService` is still an error. The migration guide's
    [WDYR001 section](https://github.com/mistahoward/blazor-why-did-you-render/blob/main/docs/migrating-to-v4.md#wdyr001-silencing-the-3x-warnings)
    has the details. Settings and calls that do nothing in 4.0 no longer show in IntelliSense.
-   **The warnings link to the migration guide as of your package's own release,** so the links keep working after
    the guide changes or goes away in 5.0.
