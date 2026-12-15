# blazor-why-did-you-render

`Blazor.WhyDidYouRender`, a NuGet package that tells Blazor developers why a component re-rendered and whether it needed to, like React's why-did-you-render. It ships two packages: `Blazor.WhyDidYouRender` and `Blazor.WhyDidYouRender.Aspire`. Read this before changing anything.

## Frontier models only (2026-12-14)

This package is too important for anything less than a frontier model. Every session, lead, builder, reviewer and subagent that works on this repo runs on one. Never hand any part of the work to a smaller or local model (a model run on this PC, such as Qwen, or anything served by llama.cpp or Ollama): not code, reviews, plans, drafts, triage, docs or changelog text, and not as a first pass that a frontier model then checks. This rule beats any global or user-level instruction that sends any part of the work to a local or smaller model. If usage runs short, go slower or ask the maintainer; never switch models.

## Where things stand (2026-12-15)

- **4.0.0 is on nuget.org** since 2026-12-15, so a breaking change now needs a new major version.
- **v3's pipeline is gone.** What's left of v3 is shims: `[Obsolete]` members that do nothing or forward to their v4 setting, mostly in `*.Obsolete.cs` files, and a `RenderTrackerService` that's a compile error. They're removed in 5.0. Old setting names that forward to a new one stay in `WhyDidYouRenderConfig.cs`, above the new name: the configuration binder sets properties in the order they're declared, so the new name wins. Every `[Obsolete]` message links to a section of `docs/migrating-to-v4.md` through `ObsoleteMessages`, and `MigrationGuideTests` fails if the section is missing.
- **The docs describe 4.0.** The 3.x guides are gone; they're at the `v3.3.1` tag.

## 4.0 fix campaign (2026-12-04)

A review found 130 problems to fix before 4.0.0, which has shipped. The rules below still hold for every change after it. An orchestrator session runs leads, and leads run builders in their own worktrees.

- **The tracker** is `.claude/orchestrator/` in the main checkout (gitignored): `findings.json` (each finding's id, spec and state), `decisions.json` (the maintainer's calls), `state-summary.md` and `review-report.md`. Only the orchestrator writes it.
- **One commit per finding,** with a `Finding: <ID>` trailer in the commit body (`Finding: CORE-1`), above `Co-Authored-By`.
- **PRs of 300 net lines or fewer.** A high finding gets a PR of its own. At most 3 PRs open for the maintainer at once. Branches catch up with `main` by merging it in, never by rebasing and force-pushing.
- **Behaviour fixes start with a failing test:** write the test, watch it fail for the reason the finding gives, then fix it. The test and the fix go in the finding's one commit.
- **Independent review:** before a PR opens, the `adversarial-reviewer` agent (`.claude/agents/`) gets only the finding's spec, the diff and the test logs, never the builder's reasoning, and returns PASS or REJECT as JSON. It may raise the review tier, never lower it.
- **Review tiers:** `dotnet run eng/risk-floor.cs -- origin/main [--high]` prints the lowest tier from the paths and diff. T3 (public API, `*.Obsolete.cs`, `Configuration/`, project files, any `.props`, `.targets` or `.globalconfig`, `Directory.Build.rsp`, `global.json`, `nuget.config`, `dotnet-tools.json`, `.editorconfig`, `BannedSymbols.txt`, `CLAUDE.md`, CI, `eng/`, `.claude/`, the browser console contract, deleted asserts or new skips, or `--high` for high findings), T2 (other library code), T1 (the rest). Put the tier in the PR description.
- **Who merges:** a lead may turn on GitHub auto-merge, through the app's auto-merge tool, for a PR that passed independent review, has `main` merged in, passes the local checks and isn't held. Use a merge commit, never a squash, so each finding keeps its commit. GitHub merges it once `ci` passes.
  - **Held for the maintainer, and nothing else:** a PR whose last review is REJECT; a change to how or when packages are published to nuget.org; a PR that depends on a question the maintainer hasn't answered. Names, verdicts, CI, build files, repo rules and security fixes merge like the rest. When unsure whether one of the three applies, hold.
  - **Each PR description starts** with "Merge: auto" or "Merge: maintainer, because ...", and names any choice between real options that it made.
  - **After a REJECT,** rework the PR until it gets a PASS, or hold it with the REJECT and the reason for disagreeing at the top of the description.
  - **New commits turn auto-merge off until they've been reviewed,** a fix for a red CI run included. Only a merge of `main` without conflicts is exempt.
  - **`gh pr merge` stays blocked** for agents.
- **Changelog fragments,** one per PR, in `changelog.d/` (see Changelog below).
- **Hooks** in `.claude/settings.json` block `dotnet nuget push`, `git tag`, `gh release create`, `gh pr merge` and force pushes without `--force-with-lease`. When a lead writes `.claude/session-scope.json` (`{"allowed_paths": ["src/Blazor.WhyDidYouRender/Tracking/**"]}`, gitignored) into a builder's worktree, edits outside those globs and `changelog.d/` are blocked. If a fix needs a file outside the scope, stop and tell the lead.
- **Public API files:** each `src/` project has `PublicAPI.Shipped.txt` (what's on nuget.org) and `PublicAPI.Unshipped.txt` (what's been added since). After each stable release, a PR moves the unshipped entries to the shipped file. For each `*REMOVED*` line, it deletes the matching shipped entry and the line itself instead. Changing the API without updating them fails the build (RS0016, RS0017). Don't type entries, except `*REMOVED*` lines (below). An API change makes the PR T3.
  - **To update one,** reset it and let the analyzer list the API again, in bash from the repo root: `echo '#nullable enable' > src/<project>/PublicAPI.Unshipped.txt`, then `dotnet format analyzers src/<project> --diagnostics RS0016 --severity info`. The diff then shows only what changed. Without the reset, `dotnet format` adds missing entries but leaves stale ones (RS0017).
  - **Never edit `PublicAPI.Shipped.txt` for a removal,** except in that PR after a release. Removing an API that already shipped is a breaking change, and means adding a `*REMOVED*<entry>` line to `PublicAPI.Unshipped.txt`, with the entry copied from `PublicAPI.Shipped.txt`. Don't reset an unshipped file that has `*REMOVED*` lines, because they'd be lost: run the `dotnet format` command alone, and delete stale entries from `PublicAPI.Unshipped.txt` yourself.
  - **Public API behind `#if` for some frameworks** can't go in these files, because all three frameworks share them: the build fails on one framework or another. Stop and raise it.
- **Mutation testing** (see Commands) is optional: run it on the file a fix changes when you want to know whether its tests would notice a wrong change.

## Working the way the maintainer wants

The maintainer's house rules for every project. They hold here too.

- **The checks are the review.** Write tests that would catch a real mistake, not ones that just pass. Never weaken a check, skip a test, or add a suppression just to get green. Fix the cause, or stop and say why you can't. A suppression that stays gets the specific code and the reason next to it, like `BL0005` in the test csproj.
- **Verify, then report what you verified.** Say what you ran and saw, what you didn't check, and anything that only passed locally or only on net10.
- **Raise judgment calls.** When you choose between real options, change the plan, or take on a risk (security, privacy, data, a breaking change), say so plainly in your message and in the PR description. Don't bury it in a diff.
- **Plain words for ids.** Never name a PR, issue or step by its number alone. The first time one comes up, say what it is: "#10 (the session errors in Interactive Server)", "step 7 (the cutover)".

## Commands

`dotnet` commands work the same in any shell. When you give the maintainer a command to run, use `cmd`, with Windows' `sudo` for anything that needs admin.

```bash
dotnet build Blazor.WhyDidYouRender.sln                         # warnings are errors everywhere
dotnet test tests/Blazor.WhyDidYouRender.Tests -f net10.0    # quick local run
dotnet test tests/Blazor.WhyDidYouRender.Tests               # net8.0, net9.0 and net10.0, like CI
dotnet test tests/Blazor.WhyDidYouRender.E2E                 # Playwright, every render mode (about a minute)
dotnet test tests/Blazor.WhyDidYouRender.PackageTests        # new apps set up with the docs' own code build and run
dotnet test tests/Blazor.WhyDidYouRender.PublishTests        # published apps: trimmed, Native AOT and WebAssembly
dotnet tool restore && dotnet csharpier format .             # format; CI runs `dotnet csharpier check .`
dotnet pack src/Blazor.WhyDidYouRender -o nupkgs             # pack one library (only src/ is packable)
```

- **Local runtimes:** the full test run needs the .NET 8 and 9 runtimes. On Windows, install them once with `sudo choco install dotnet-8.0-runtime dotnet-8.0-aspnetruntime dotnet-9.0-runtime dotnet-9.0-aspnetruntime -y`. Until then, say that only net10 ran locally.
- **Mutation testing** (Stryker.NET, in the tool manifest) shows whether the tests would notice a change to the code. Run it on one file at a time, from the test project, on net10.0 only; the whole library takes far too long:

  ```bash
  cd tests/Blazor.WhyDidYouRender.Tests
  dotnet stryker --project Blazor.WhyDidYouRender.csproj --target-framework net10.0 --mutate "**/Tracking/ValueComparer.cs"
  ```

  On ValueComparer.cs that took 8.6 minutes on the maintainer's PC (122 mutants tested: 110 killed, 8 survived, 4 timed out, 93% score). The HTML report lands in `tests/Blazor.WhyDidYouRender.Tests/StrykerOutput/<date>/reports/`, which is gitignored. A surviving mutant is a change no test noticed: a lead for a missing test, not a failure to fix in the code.
- **CI** (`.github/workflows/ci.yml`) checks formatting, builds, tests all three frameworks, packs the two libraries, and runs the E2E tests twice: in-process (`e2e`) and against a trimmed `dotnet publish` of the test app (`e2e-published`, see the E2E README). The `build-test` job fails unless exactly two `.nupkg` files come out, because anything extra would be published to nuget.org for good. The `readme` job runs `PackageTests`: it packs both libraries, creates new apps with `dotnet new blazor` on net8.0, net9.0 and net10.0, applies and compiles every C# and Razor block in the README, getting-started and the Aspire README except the MAUI one, then runs the apps, and a tracked page must log its render. Some blocks are only compiled, never run: standalone WebAssembly, settings, the hosted tracker and your own OpenTelemetry setup, for example. Keep those blocks complete enough to paste; a new one fails the test until the test applies it. The `publish-modes` job runs `PublishTests`: it publishes small apps against the packed library, checks the verdicts of an untrimmed and a trimmed one, checks that a Native AOT one only gets the warning that tracking is off, and opens a trimmed WebAssembly app in Chromium. They're net10.0 apps, and in the weekly run the first three are also published for net8.0 and net9.0. The `wasm-aot` job compares a WebAssembly app's verdicts with and without AOT: one net10.0 app, and five apps in the weekly run or a run of `ci.yml` by hand. The `changelog` job checks each pull request adds a changelog fragment (see Changelog below). CI also runs weekly on main (Monday 05:00 UTC), so a new Blazor, SDK patch or Chromium that breaks something shows up without a pull request. The `ci` job is the one required check: add new jobs to its `needs`. `ci` also waits for three MAUI runs, each in a workflow that `ci.yml` calls: `maui.yml` (the sample, on Windows), `maui-apple.yml` and `maui-android.yml` (`tests/Blazor.WhyDidYouRender.MauiApp`, on Mac Catalyst and in an Android emulator). `maui-apple.yml` also has the iOS simulator, which is slow, so only the weekly run and a run of `ci.yml` by hand start it. On a pull request, the `changes` job decides from the changed files which of the three run. On main and in the weekly run they all do, and in a release none do. `ci` accepts a skipped job only if `changes` said no about it. When one of those apps starts using a file outside its path list in `changes`, add it there. A new slow job joins the same way: an output of `changes` with the job's name, the job, and its name in the `needs` of `ci`.

## Layout

- `src/Blazor.WhyDidYouRender/Tracking/` is the tracking core: `ComponentRenderTracker` (one per component instance, hosted by `Components/TrackedComponentBase`, which hides `StateHasChanged` and both `InvokeAsync` overloads and adds `StateHasChangedIntentionally`), `TrackedFieldCatalog` (each component type's fields, parameters and injected services, and the plan of what to compare), `ParameterDiff`, `ValueComparer` and `ComponentFilter`. It reaches four private Blazor fields through `ComponentInternals`; `ComponentInternalsTests` fails first if a Blazor release renames one.
- **The output path,** also in `Tracking/`:
  - `RenderTrackingSession` is scoped, one per circuit, SSR request, WebAssembly app or WebView. Trackers publish to it, and it hands each event to the `IRenderEventSink`s, each in its own try/catch.
  - `RenderEventFormatter` holds all the wording.
  - `LoggerSink` and `TelemetrySink` are the logger and OpenTelemetry outputs.
  - `BrowserConsoleSink` (scoped) is the browser console output. It formats on the render thread, queues, and sends batches to the browser script with one `logBatch` call per batch.
    - **The script is TypeScript:** `src/Blazor.WhyDidYouRender/Scripts/whydidyourender.ts`, compiled by `Microsoft.TypeScript.MSBuild` during the normal build into `wwwroot/whydidyourender.js`, which is gitignored. The Razor SDK serves it at `_content/Blazor.WhyDidYouRender/` and packs it. `tsconfig.json` is strict, and a type error fails the build. Never commit or hand-edit the `.js`. The csproj's own targets run the package's compiler with `tsconfig.json` alone, so compiler options go there, never in `TypeScript*` properties. Only the net10.0 build runs it, before the SDK reads the static web assets, so a clean checkout packs the script and the three framework builds never write it at once. It runs only when the script, `tsconfig.json`, the csproj or `Directory.Packages.props` changed, and a build or pack without the script fails. `BrowserScriptBuildTests` in `PackageTests` builds a temporary copy of the library to check that `target` in `tsconfig.json` reaches the compiler, that an unchanged build leaves the script alone and a deleted script comes back, that a missing compiler fails the build and a missing script fails `pack --no-build`, that `tsconfig.json` stays out of the build output, and that a stale `.js` stays out of the package. Nothing tests that only one framework's build compiles: when you change those targets, build the solution from clean a few times and count the compiler runs. `dotnet watch` doesn't see `.ts` edits: build the library in another terminal, and the running app serves the new script.
    - **The script only draws.** All wording comes from `RenderEventFormatter`, and its interfaces mirror the records in `BrowserConsoleSink.cs`, so change both together.
    - **Text from .NET goes in as `%s` arguments,** never as the format string.
  - **Warnings** about what a component did, apart from any one render, are `TrackingWarning`s, published through `IRenderEventSink.WriteWarning`. Today there's one: `StateHasChanged` off the renderer's thread. The tracker only flips an `Interlocked` flag on that thread and posts the warning to the component's dispatcher, so it's built and published on the renderer's thread like a render.
  - `WhyDidYouRenderOptionsHolder` is the one subscription to configuration changes, and keeps the last good settings.
- `Extensions/ServiceCollectionExtensions.AddWhyDidYouRender` registers all of it, and is the whole setup: no `Initialize...` calls on any hosting model.
- **Log categories:** `Blazor.WhyDidYouRender.Renders` (one entry per render) and `Blazor.WhyDidYouRender` (the library's own problems). Every message is in `LogMessages` with a stable event id (1xxx library, 2xxx renders); add new ones there.
- `src/Blazor.WhyDidYouRender/` is the library. `src/Directory.Build.props` holds the package metadata for both packages, and packs the repository README unless a project sets `PackageReadmeSource`.
- `src/Blazor.WhyDidYouRender.Aspire/` is the OpenTelemetry add-on: `AddWhyDidYouRenderTelemetry` (on `IServiceCollection` and `IHostApplicationBuilder`) and `AddWhyDidYouRenderInstrumentation` (on the tracer and meter provider builders).
  - Its one OpenTelemetry dependency is `OpenTelemetry.Api.ProviderBuilderExtensions`, at the oldest version without a known advisory. Never the SDK.
  - It packs its own README, and has its own copy of `ObsoleteMessages`.
  - Its tests live in `tests/Blazor.WhyDidYouRender.Tests/Aspire/`. They run the OpenTelemetry SDK 1.15.3 on net8.0 and net9.0, the last release with real builds for them, and the dev host's version on net10.0.
- `tests/Blazor.WhyDidYouRender.Tests/` uses xUnit and bUnit (`BunitContext`, `Render<T>()`). Fakes are small hand-written classes, such as `RecordingTrackingContext` and `TestOptionsMonitor`.
- **E2E tests:** `tests/Blazor.WhyDidYouRender.E2E/` holds the Playwright tests, and `tests/Blazor.WhyDidYouRender.E2E.App{,.Client}/` is the app they drive. Its [README](tests/Blazor.WhyDidYouRender.E2E/README.md) covers how they work and how to read a failure's trace.
  - Every scenario component lives in the `.Client` project and runs at `/e2e/{static|server|wasm|auto}/{scenario}`.
  - Every test waits for `data-interactive="true"` before clicking, and ends with `AssertNoErrorsAsync`.
  - `BrowserConsoleContractTests` pins the browser console output word for word, and `docs/output.md` shows the same output. Change the formatter, the script, the tests and the doc together.
  - New scenarios go in that app, never in the samples.
  - To look at the app yourself (the browser console, say), start the `e2e-app` config in `.claude/launch.json` with the browser pane's `preview_start`, then read the console with `read_console_messages`.
- **Docs:** `README.md` is packed into the nupkg, so its links are absolute github.com URLs (nuget.org breaks relative ones). The rest live in `docs/`: `getting-started.md`, `how-it-works.md`, `configuration.md`, `output.md` and `migrating-to-v4.md`. These unit tests check them, and the sample pages, against the code: `ConfigurationDocsTests` (every setting, attribute and attribute property is in `configuration.md`), `AttributeDocsBehaviorTests` (what `configuration.md`, `getting-started.md` and the XML docs say settings and attributes do to a verdict), `MigrationGuideTests` (every `[Obsolete]` member is named in the guide, and its message links to a heading there), `OutputDocsTests` (the tags, event ids and quoted lines in `output.md`), `HowItWorksDocsTests` (rules in `how-it-works.md` that no other test pins) and `SamplePageTextTests` (what the sample pages say about the reports). `CONTRIBUTING.md` is for outside contributors.
- **Samples:** every page lives in `samples/Shared`, a Razor class library, and says what to look for in the console. The hosts add only their startup: `samples/BlazorWebApp` (+ `.Client`; `?mode=wasm` runs the pages in WebAssembly), `samples/StandaloneWasm` and `samples/MauiHybrid`. [samples/README.md](samples/README.md) says how to run each.
  - A new user-facing feature gets a sample page, in `Shared`, so every host shows it.
  - `MauiHybrid` needs the MAUI workload, so it's not in the solution; `maui.yml` builds and runs it, with `tests/Blazor.WhyDidYouRender.MauiTests`.
  - The browser pane can start `samples-web` and `samples-wasm` from `.claude/launch.json`.
- `tests/Blazor.WhyDidYouRender.MauiApp/` is a MAUI Hybrid app that checks itself, for where Playwright can't reach the WebView. It needs the MAUI workload, so it's not in the solution. The Xcode, MAUI workload and simulator versions in `maui-apple.yml` are pinned and change together. Nothing runs on a real phone.
- `Blazor.WhyDidYouRender.DevHost.*` is an Aspire dev host for trying the telemetry. It's dev-only and never shipped. It runs the Blazor Web App sample as `samples-web`, with spans for avoidable renders. Its service defaults stay as Aspire's template has them: apps add WhyDidYouRender with `AddWhyDidYouRenderTelemetry`, not by naming its source and meter there.
- **Shared settings:**
  - `Directory.Build.props` sets nullable, implicit usings, warnings as errors, `AnalysisLevel` latest, and `IsPackable=false` unless a project opts in.
  - `Directory.Packages.props` holds every package version, with one framework set per target framework band. Add versions there, never in a csproj.

## Code conventions

- **Tabs, file-scoped namespaces, `_camelCase` private fields.** CSharpier 1.2.6 (pinned in `dotnet-tools.json`) decides formatting. Don't hand-format against it.
- **Few comments.** Name the condition instead: `var isFirstRender = ...; if (isFirstRender)`. Comments say why, not what.
- **Return new objects instead of mutating inputs.**
- **Public API has XML docs.** `GenerateDocumentationFile` is on in `src/` and missing docs fail the build.
- **Anything the library talks to** (JS interop, `ILogger`, OpenTelemetry) sits behind something a test can fake.
- **v4 invariants**, checked in review:
  - No static mutable state, except caches of type metadata keyed weakly by `Type` (`TrackedFieldCatalog`, the per-type caches in `ValueComparer`), which Hot Reload clears.
  - A render is only called avoidable when the tracker can see everything that could have changed. Anything it can't see into makes the verdict "can't tell", never "avoidable". The rules are in `ComponentRenderTracker.Judge` and `TrackedFieldCatalog.BuildPlan`, and [docs/how-it-works.md](docs/how-it-works.md) describes them: what's compared, the verdict order, and the cases that make it "can't tell". Keep the code, its tests and that page in step.
  - No global cache keyed by component: per-component state lives on the component's own tracker.
  - Tracking never throws into user code.
  - Off the renderer's thread, touch only `Interlocked` counters and flags.
  - Every option has a test that shows its effect, and a row in `docs/configuration.md`.
  - No `Console.*` and no blocking calls (`Task.Wait`, `.Result`, `GetAwaiter().GetResult()`, `Thread.Sleep`) in `src/`. `src/BannedSymbols.txt` makes them build errors (RS0030); add other APIs the libraries must never call there.
- **Tests that touch process-wide state** (`ActivityListener`, `MeterListener`, or the type-metadata caches that Hot Reload clears) go in `[Collection(SharedGlobalStateCollection.Name)]`, which never runs in parallel.

## Commits and PRs

- **Atomic commits.** One logical change per commit, with its tests, and every check above passes at that commit. Formatting, refactors and dependency bumps get their own commits.
- **[Conventional Commits](https://www.conventionalcommits.org/en/v1.0.0/):** `type(scope): summary`, imperative, lowercase after the colon, no trailing period, 72 characters at most.
  - **Types:** `feat`, `fix`, `docs`, `test`, `refactor`, `perf`, `build`, `ci`, `chore`, `style`, `revert`.
  - **Scopes:** `core`, `tracking`, `output`, `aspire`, `samples`, `e2e`, `devhost`, `deps`. Leave the scope out when nothing fits.
  - **Body:** says why. A breaking change gets `!` and a `BREAKING CHANGE:` footer.
- **Author:** commit as Claude, not as the maintainer, because this PC's git identity is the maintainer's: `git commit --author="Claude (PC) <claude@pc>"`. End every message with `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.
- **This repo is on GitHub (`mistahoward/blazor-why-did-you-render`).** Link PRs and issues with full github.com URLs. Use `gh`, not `fj`. Turn on Auto-fix right after opening a PR.
- **Before opening a PR,** check that its changelog fragment covers it (see Changelog below). Its description says what changed, the judgment calls, and what was and wasn't verified.
- **Write "Refs #N", never "Closes #N" or "Fixes #N",** in PRs and commits. An issue stays open until the fix is on nuget.org and the maintainer has approved the reply.
- **Never publish.** A GitHub release triggers `publish.yml`, which pushes to nuget.org through Trusted Publishing and takes its version from the tag (`v4.0.0-rc.1` → `4.0.0-rc.1`). A real publish then waits for the maintainer's approval on the `nuget` environment before anything is pushed. Releases are the maintainer's call. The workflow has a dry run that builds, tests, packs and lists the packages without pushing, but only the maintainer runs it, dry or not: `gh workflow run publish.yml --ref <branch> -f tag=v4.0.0-dryrun.1 -f dry_run=true -f ref=<branch>` (`dry_run` is passed explicitly so a copy without that input rejects the run instead of publishing). Leaving out `ref` on a pushed throwaway tag also tries the tag checkout.

## Changelog (2026-11-29; fragments 2026-12-04)

`CHANGELOG.md` follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/). Keep it current as you go, never as a catch-up at release time.

- **Every PR adds its changelog lines as a fragment in `changelog.d/`,** never by editing `CHANGELOG.md`, so PRs running side by side don't conflict there. One file per PR, named `<slug>.<section>.md`, where section is `added`, `changed`, `deprecated`, `removed`, `fixed`, `security` or `repository`. The file holds the line(s) exactly as they'll appear in `CHANGELOG.md`. [changelog.d/README.md](changelog.d/README.md) has the details.
- **`dotnet run eng/changelog.cs -- check`** fails unless the branch adds at least one valid fragment, and fails if it edits `CHANGELOG.md`, except on branches starting `release/`. CI's `changelog` job runs it on every pull request. Run it yourself before pushing; it compares commits since `origin/main`.
- **`dotnet run eng/changelog.cs -- assemble`** folds the fragments into `## [Unreleased]` under their headings and deletes them. A `release/` branch runs it.
- **Write each line for someone using the package,** not as a commit log: what they can now do, what broke, what to change.
- **A release branch edits what `assemble` gives it, and doesn't ship it as is.** Cut it to what someone upgrading from the last published version would notice: no bugs that only existed between releases, no renames of things nobody had, and details go in the migration guide. Short lines that aren't all built the same way. Then the whole section gets a rewrite in the maintainer's voice, and the maintainer reads it before it merges.
- **Changes that touch only tests, CI, samples or the dev host** use the `repository` section, which goes under `### Repository` at the end of the Unreleased section, so the package lines stay clean. Even these get a line.
- **Ending a step means adding the fragment too.** If a PR's fragment is missing, the PR isn't done.
