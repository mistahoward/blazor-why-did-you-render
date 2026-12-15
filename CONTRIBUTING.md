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
| `dotnet build Blazor.WhyDidYouRender.sln` | Builds everything but the MAUI sample and the MAUI test app. Warnings are errors. |
| `dotnet test tests/Blazor.WhyDidYouRender.Tests -f net10.0` | The unit tests, on .NET 10 only. Takes a few seconds. |
| `dotnet test tests/Blazor.WhyDidYouRender.Tests` | The unit tests on .NET 8, 9 and 10, the way CI runs them. |
| `dotnet test tests/Blazor.WhyDidYouRender.E2E` | The Playwright tests, in every render mode. About a minute. The first run downloads Chromium. |
| `dotnet test tests/Blazor.WhyDidYouRender.PackageTests` | Packs both libraries, then builds and runs nine new apps set up with the docs' own code, three each on .NET 8, 9 and 10. Also checks how the build compiles the browser script. Needs nuget.org and the .NET 8 and 9 ASP.NET Core runtimes. A few minutes. |
| `dotnet test tests/Blazor.WhyDidYouRender.PublishTests` | Publishes a small app untrimmed, trimmed with each `TrimMode` and with Native AOT, against the packed library, and checks its verdicts and that the library adds no trim warnings. Also opens tracked pages in a trimmed WebAssembly app, with each `TrimMode`, in Chromium, which the first run downloads, and runs the verdict checks there too. A minute or two, and `dotnet test` on the whole solution runs it too. Needs nuget.org and [the C++ tools](#native-aot). |
| `dotnet csharpier format .` | Formats the code. Run `dotnet tool restore` once first. CI runs `dotnet csharpier check .` |
| `dotnet run --project samples/BlazorWebApp` | The sample app. [samples/README.md](samples/README.md) has the others. |

The E2E tests have [their own README](tests/Blazor.WhyDidYouRender.E2E/README.md), including how to read a failed
test's trace.

### Native AOT

`PublishTests` compiles an app with Native AOT, which needs a C++ linker. Without one, that test fails and says so.

- **Windows:** Visual Studio with "Desktop development with C++", or its Build Tools with the same workload:
  `sudo choco install visualstudio2022buildtools visualstudio2022-workload-vctools -y`.
- **Ubuntu:** `sudo apt install clang`, and `zlib1g-dev` for .NET 8. **macOS:** `xcode-select --install`.

It runs on .NET 10 only, like CI on a pull request. Set `PUBLISH_TEST_FRAMEWORKS` to `net8.0 net9.0 net10.0` for what CI
runs weekly. That one doesn't cover the WebAssembly apps, though. Those are in the next part.

### WebAssembly with AOT

`PublishTests` can also publish the WebAssembly app with `RunAOTCompilation`, and check that its verdicts are the same.
That takes minutes and needs the `wasm-tools` workload, so it only runs where `PUBLISH_TEST_WASM_AOT` is `true`, like in
CI's `wasm-aot` job. Without the workload, it fails then and says so.

`PUBLISH_TEST_WASM_APPS` says which apps to try, with or without AOT. It's `net10.0` unless you set it, and can have any
of these, with spaces between them:

| App | What it is | Workload for AOT |
| --- | --- | --- |
| `net10.0` | A standalone WebAssembly app | `wasm-tools` |
| `net10.0-full` | The same, with `TrimMode` `full` | `wasm-tools` |
| `net10.0-web-app` | A Blazor Web App with its components in WebAssembly | `wasm-tools` |
| `net9.0` | The standalone app on .NET 9 | `wasm-tools-net9` |
| `net8.0` | The standalone app on .NET 8 | `wasm-tools-net8` |

CI tries them all with AOT every week, and when someone runs its workflow by hand. What it found is in a file per app, like
`WebAssembly-net10.0-AOT.found.log`, in the `publish-logs` folder next to the built tests.

Run the workflow by hand on `main`, or on a branch with no pull request. It reports a check called `ci` on the branch's
latest commit, the same name a pull request needs, so on a pull request's branch it could stand in for the real one, or
add a failed one.

## Where things are

- `src/Blazor.WhyDidYouRender/` is the library. `Tracking/` is the core of it: `ComponentRenderTracker` (one per
  component), `TrackedFieldCatalog` (what each component type has), `ParameterDiff` and `ValueComparer`, and the
  outputs (`LoggerSink`, `BrowserConsoleSink`, `TelemetrySink`). `RenderEventFormatter` holds all the wording.
- `src/Blazor.WhyDidYouRender/Scripts/whydidyourender.ts` is the browser console script. The build compiles it, so
  never edit or commit the `.js`.
- `src/Blazor.WhyDidYouRender.Aspire/` is the OpenTelemetry add-on.
- `tests/Blazor.WhyDidYouRender.Tests/` has the unit tests (xUnit and bUnit). `tests/Blazor.WhyDidYouRender.E2E/`
  has the Playwright tests, and `tests/Blazor.WhyDidYouRender.E2E.App*` the app they drive.
  `tests/Blazor.WhyDidYouRender.PackageTests/` tries the packages and the docs' code in new apps.
- `samples/` has the sample apps. Every page lives in `samples/Shared`, so every sample shows it. A new feature gets a
  page there.
- `Blazor.WhyDidYouRender.DevHost.*` is an Aspire host for trying the OpenTelemetry output. It's never published.
- `Directory.Packages.props` has every package version. Add new ones there, not in a project file.

[CLAUDE.md](CLAUDE.md) goes into more detail, and it's what the AI assistant working on this repo reads.

## The rules

- **No false "avoidable".** A render only gets called avoidable when the tracker can see everything that could have
  changed. Anything it can't see into makes it "can't tell". The rules live in `ComponentRenderTracker.Judge`
  and `TrackedFieldCatalog.BuildPlan`, and [How it works](docs/how-it-works.md#the-verdict) describes them. Change the
  code and the page together, with tests.
- **Tracking never throws into the app's code,** and never holds up a render.
- **No static mutable state,** except caches of type information keyed by `Type`, which Hot Reload clears. What a
  component's tracking knows lives on its tracker.
- **Off the renderer's thread, touch only `Interlocked` counters and flags.**
- **Every setting has a test that shows its effect,** and a row in [configuration.md](docs/configuration.md). Another
  test fails if the row is missing.
- **No `Console.*` and no blocking calls in `src`,** like `Task.Wait`, `.Result`, `GetAwaiter().GetResult()` or
  `Thread.Sleep`. The build bans them (RS0030).
- **Public API has XML docs,** and is listed in the project's `PublicAPI.Shipped.txt` (already released) or
  `PublicAPI.Unshipped.txt` (new since then). The build fails if a doc is missing (CS1591), or if the lists are out of date
  (RS0016 or RS0017). For new API, your IDE's quick fix updates the list, and so does
  `dotnet format analyzers <csproj> --diagnostics RS0016 --severity info`. Removing or changing released API is a
  breaking change: leave `PublicAPI.Shipped.txt` alone, and add its old line to `PublicAPI.Unshipped.txt` with
  `*REMOVED*` in front.
- **Tests catch real mistakes.** Check that a new test fails without your change. Never skip a test, weaken a check
  or add a suppression just to get to green.

Changing what the browser console prints means changing four things together: `RenderEventFormatter`, the script,
`BrowserConsoleContractTests` (which pins the output word for word) and [output.md](docs/output.md). Any change to the
script also needs a new `BrowserConsoleSink.ScriptVersion`, so browsers don't keep using the old one from their cache. A
unit test fails until you set it, and tells you the value.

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
  host use the `repository` section. Once you've committed, `dotnet run eng/changelog.cs -- check` checks your branch.
- **Say what you verified** in the pull request: what you ran, and what you didn't.

CI checks the changelog fragment and formatting, builds, runs the unit tests on .NET 8, 9 and 10, packs the two
packages, runs the package tests, runs the publish tests (trimmed, Native AOT and WebAssembly AOT apps), and runs the
E2E tests twice: against the app in-process, and published with trimming.
If you change the library, the shared sample pages or the MAUI sample, a Windows job builds the MAUI sample,
runs it and clicks through its pages. If you change the library or `tests/Blazor.WhyDidYouRender.MauiApp`, a macOS job
runs that app on Mac Catalyst and a Linux job runs it in an Android emulator, and it checks itself. The iOS simulator is
slow, so it only runs once a week, on main. Nothing runs on a real iPhone, iPad or Android phone.

## Releases

Maintainers publish releases. A GitHub release publishes both packages to nuget.org, with the version from its tag.
