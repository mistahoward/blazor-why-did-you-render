-   **On .NET 10 the package now needs ASP.NET Core 10.0.16 or later.** That release has Microsoft's fix for
    [CVE-2026-136568](https://github.com/advisories/GHSA-rqwp-67g9-2w53), a denial of service in ASP.NET Core. The
    package used to accept 10.0.1, which let an app restore an affected `Microsoft.Extensions.Validation`. Raising the
    package doesn't patch the ASP.NET Core runtime your server runs on: update that to 10.0.16 or later too. .NET 8 and
    .NET 9 apps aren't affected.
