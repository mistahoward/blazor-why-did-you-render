# Contributing

Thanks for helping out! Bug reports, fixes and ideas are all welcome here.

## Reporting a bug

[Open an issue](https://github.com/mistahoward/blazor-why-did-you-render/issues/new) with:

- the package version and .NET version;
- the hosting model and render mode: Blazor Server, WebAssembly, Auto, static SSR or MAUI Hybrid;
- the smallest component that shows the problem;
- what WhyDidYouRender printed for it, with `Verbosity` set to `Verbose`, and what you expected.

If you think a verdict is wrong, that's a bug worth reporting - especially an "avoidable" that wasn't.
WhyDidYouRender should say "can't tell" before it ever guesses. [How it works](docs/how-it-works.md) has the rules it
follows.

## Setting up

You'll need a .NET 10 SDK from the 10.0.1xx band (a version like 10.0.115), plus the .NET 8 and 9 runtimes to run the
tests on every framework the package supports. `global.json` picks the newest 10.0.1xx you have, and a newer band such
as 10.0.2xx won't do: each band can bring new warnings, and warnings are errors here. Other SDKs can stay installed.
On Windows, with [Chocolatey](https://chocolatey.org/), from Command Prompt:

```cmd
sudo choco install dotnet-10.0-sdk-1xx dotnet-8.0-runtime dotnet-8.0-aspnetruntime dotnet-9.0-runtime dotnet-9.0-aspnetruntime -y
```

`sudo` needs Windows' sudo turned on once (Settings › System › For developers › Enable sudo). On macOS and Linux,
pick a 10.0.1xx SDK on the [.NET 10 download page](https://dotnet.microsoft.com/download/dotnet/10.0), and get the .NET 8
and 9 runtimes from [dot.net](https://dot.net).

Then build and test. These `dotnet` commands work the same in any shell:

```cmd
dotnet build Blazor.WhyDidYouRender.sln
dotnet test tests/Blazor.WhyDidYouRender.Tests -f net10.0
```

| Command | What it does |
| --- | --- |
| `dotnet build Blazor.WhyDidYouRender.sln` | Builds everything. Warnings are errors. |
| `dotnet test tests/Blazor.WhyDidYouRender.Tests -f net10.0` | The unit tests, on .NET 10 only. Takes a few seconds. |
| `dotnet test tests/Blazor.WhyDidYouRender.Tests` | The unit tests on .NET 8, 9 and 10, the way CI runs them. |
| `dotnet test tests/Blazor.WhyDidYouRender.E2E` | The Playwright tests, in every render mode. About a minute. The first run downloads Chromium. |
| `dotnet test tests/Blazor.WhyDidYouRender.PackageTests` | Packs both libraries, then builds and runs six new apps set up with the docs' own code, two each on .NET 8, 9 and 10. Needs nuget.org and the .NET 8 and 9 ASP.NET Core runtimes. One to two minutes. |
| `dotnet tool restore && dotnet csharpier format .` | Formats the code. CI runs `dotnet csharpier check .` |
| `dotnet run --project samples/BlazorWebApp` | The sample app. [samples/README.md](samples/README.md) has the others. |

The E2E tests have [their own README](tests/Blazor.WhyDidYouRender.E2E/README.md), including how to read a failed
test's trace.

## Where things are

- `src/Blazor.WhyDidYouRender/` is the library. `Tracking/` is the core of it: `ComponentRenderTracker` (one per
  component), `TrackedFieldCatalog` (what each component type has), `ParameterDiff` and `ValueComparer`, and the
  outputs (`LoggerSink`, `BrowserConsoleSink`, `TelemetrySink`). `RenderEventFormatter` holds all the wording.
- `src/Blazor.WhyDidYouRender/Scripts/whydidyourender.ts` is the browser console script. The build compiles it, so
  never edit or commit the `.js`.
- `src/Blazor.WhyDidYouRender.Aspire/` is the OpenTelemetry add-on.
- `tests/Blazor.WhyDidYouRender.Tests/` has the unit tests (xUnit and bUnit). `tests/Blazor.WhyDidYouRender.E2E/`
  has the Playwright tests, and `tests/Blazor.WhyDidYouRender.E2E.App*` the app they drive.
- `samples/` has the sample apps. Every page lives in `samples/Shared`.

[CLAUDE.md](CLAUDE.md) goes into more detail, and it's what the AI assistant working on this repo reads.

## The rules

- **No false "avoidable".** A render only gets called avoidable when the tracker can see everything that could have
  changed. Anything it can't see into makes it "can't tell". The rules live in `ComponentRenderTracker.Judge`, and
  [How it works](docs/how-it-works.md#the-verdict) describes them. Change both together, with tests.
- **Tracking never throws into the app's code,** and never holds up a render.
- **No static mutable state,** except caches of type information keyed by `Type`, which Hot Reload clears. What a
  component's tracking knows lives on its tracker.
- **Off the renderer's thread, touch only `Interlocked` counters and flags.**
- **Every setting has a test that shows its effect,** and a row in [configuration.md](docs/configuration.md). A test
  fails if one is missing.
- **No `Console.*` in `src`.** The build bans it.
- **Public API has XML docs.** A missing one fails the build.
- **Tests catch real mistakes.** Check that a new test fails without your change. Never skip a test, weaken a check
  or add a suppression just to get to green.

Changing what the browser console prints means changing four things together: `RenderEventFormatter`, the script,
`BrowserConsoleContractTests` (which pins the output word for word) and [output.md](docs/output.md).

## Code style

Tabs, file-scoped namespaces and `_camelCase` private fields. CSharpier decides formatting, so run it instead of
formatting by hand. Prefer names over comments: `var isFirstRender = ...; if (isFirstRender)`. A comment says why,
not what.

## Commits and pull requests

- **One logical change per commit,** with its tests, and the build and tests pass at every commit.
- **[Conventional Commits](https://www.conventionalcommits.org/en/v1.0.0/):** `type(scope): summary`, lowercase
  after the colon, no period, 72 characters at most. Scopes: `core`, `tracking`, `output`, `aspire`, `samples`,
  `e2e`, `devhost`, `deps`. A breaking change gets `!` and a `BREAKING CHANGE:` footer.
- **Every pull request adds a changelog fragment,** a file in [changelog.d/](changelog.d/README.md) named
  `<slug>.<section>.md`, holding the line(s) for [CHANGELOG.md](CHANGELOG.md) written for someone using the package.
  Don't edit `CHANGELOG.md` itself: fragments are folded in at release time. Changes to tests, CI, samples or the dev
  host use the `repository` section. `dotnet run eng/changelog.cs -- check` checks your branch, and CI runs it too.
- **Say what you verified** in the pull request: what you ran, and what you didn't.

CI checks the changelog fragment and formatting, builds, runs the unit tests on .NET 8, 9 and 10, packs the two packages, and runs the E2E tests
against the app in-process and published with trimming.

## Releases

Maintainers publish releases. A GitHub release publishes both packages to nuget.org, with the version from its tag.
