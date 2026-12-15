# Migrating to 4.0

4.0 rebuilds how renders get tracked from the ground up. The good news: for most apps, migrating is just two things.

1. Keep calling `AddWhyDidYouRender(...)`, and delete every `Initialize...` call.
2. Keep inheriting from `TrackedComponentBase`.

The rest of this guide is everything else that changed, for apps that used more than that. Coming from 2.x? The
[3.x migration guide](https://github.com/mistahoward/blazor-why-did-you-render/blob/v3.3.1/MIGRATION-GUIDE.md)
covers that step first.

## WDYR001: silencing the 3.x warnings

Everything 4.0 keeps only so 3.x code compiles is marked `[Obsolete]`, and every one of them warns under the same
id, `WDYR001`, in both packages. If your project treats warnings as errors, those warnings stop the build. The
sections below say what to change for each one. While you work through them, you can silence only this library's
warnings in your `.csproj`:

```xml
<PropertyGroup>
  <NoWarn>$(NoWarn);WDYR001</NoWarn>
</PropertyGroup>
```

Or keep seeing them, without failing the build:

```xml
<PropertyGroup>
  <WarningsNotAsErrors>$(WarningsNotAsErrors);WDYR001</WarningsNotAsErrors>
</PropertyGroup>
```

In 3.x these warnings were the general `CS0618`. An existing `#pragma warning disable CS0618` or
`<NoWarn>CS0618</NoWarn>` no longer covers this library's warnings, so switch it to `WDYR001`.

Using `RenderTrackerService` stays a compile error either way, because there's nothing left to call. Settings and
calls that do nothing in 4.0 are also hidden from IntelliSense, so new code doesn't pick them up.

## Package versions 4.0 needs

Most apps get these on their own when they restore. You only have to do something if your app references an older
version itself:

- **.NET 8:** `System.Diagnostics.DiagnosticSource` 9.0.23 or later.
- **.NET 10:** version 10.0.16 or later of the ASP.NET Core and `Microsoft.Extensions` packages it uses, like
  `Microsoft.AspNetCore.Components.Web`. That fixes
  [CVE-2026-136568](https://github.com/advisories/GHSA-rqwp-67g9-2w53). The package can't update the runtime on your
  server, so update that too.
- **Blazor.WhyDidYouRender.Aspire:** `OpenTelemetry.Api.ProviderBuilderExtensions` 1.15.3 or later.

If a project references an older version of one of these directly, restore fails with NU1605 until you raise or remove
that reference.

## Remove the Initialize calls

`AddWhyDidYouRender` does all of the setup now, on every hosting model. These calls still compile, but they don't
do anything, and they're gone in 5.0:

- `InitializeSSRServices`
- `InitializeAsync`
- `InitializeServerAsync`
- `InitializeWasmAsync`
- `InitializeWhyDidYouRenderAsync`

## `RenderTrackerService` is gone

v3 kept every component's state in one static `RenderTrackerService.Instance`. In 4.0, each tracked component has
its own `ComponentRenderTracker` instead. Renders get reported through `ILogger` (category
`Blazor.WhyDidYouRender.Renders`), OpenTelemetry and the browser console.

Code that used `RenderTrackerService` won't compile anymore. If a component can't inherit from
`TrackedComponentBase` because it already inherits from a component library's base class, it can host a
`ComponentRenderTracker` itself.
[Getting started](getting-started.md#components-that-already-have-a-base-class) shows how.

## `WhyDidYouRenderConfig` is no longer a service

3.x registered the settings object itself, so a component could inject it. 4.0 uses .NET's options instead. Injecting
`WhyDidYouRenderConfig` still compiles, but it throws when the component renders, and
`GetService<WhyDidYouRenderConfig>()` returns null. Inject `IOptionsMonitor<WhyDidYouRenderConfig>` and read
`CurrentValue`.

Before:

```razor
@using Blazor.WhyDidYouRender.Configuration
@inject WhyDidYouRenderConfig Config

<p>Tracking is turned @(Config.Enabled ? "on" : "off") in the settings.</p>
```

After:

```razor
@using Blazor.WhyDidYouRender.Configuration
@using Microsoft.Extensions.Options
@inject IOptionsMonitor<WhyDidYouRenderConfig> Options

<p>Tracking is turned @(Options.CurrentValue.Enabled ? "on" : "off") in the settings.</p>
```

- **The settings can change while the app runs.** On Server they follow the configuration when it reloads, so read
  `CurrentValue` each time instead of keeping the object.
- **Only read it.** Changing the object doesn't change what the tracker does. In 3.x it mostly didn't either: the
  tracker had its own copy, so `Config.Enabled = false` left tracking on. To change a setting, change the
  configuration or the `AddWhyDidYouRender` call.

## `IHttpContextAccessor` is no longer registered for you

v3's `AddWhyDidYouRender` called `AddHttpContextAccessor()`. 4.0 doesn't use `HttpContext` at all. If your app was
counting on the library to register it, add `builder.Services.AddHttpContextAccessor()` yourself.

## Renders show in the browser console by default

3.x wrote renders through `ILogger` unless you set `Output`. In 4.0 the default is `Both`: `ILogger` and the user's
own browser console. In WebAssembly, where `ILogger` already writes to the browser console, each render still only
shows up once. If you'd rather keep 3.x's output, set `Output = TrackingOutput.Console`.

The browser console shows your components' field and parameter values, and on Server those are server memory. So a
server outside the Development environment keeps the browser console off, logs once that it did, and keeps writing to
`ILogger`. If you deploy with tracking on, that's what you'll see in production. `AllowBrowserConsoleOutsideDevelopment`
turns the browser console on there. Before you set it, [Privacy](configuration.md#privacy) says how to keep out values
users mustn't see.

3.x called the browser's `console` functions directly. 4.0 loads a script,
`_content/Blazor.WhyDidYouRender/whydidyourender.js`, as a JavaScript module, so two things can now stop it:

- **Static web assets.** The app has to serve them, with `MapStaticAssets()` or `UseStaticFiles()`.
- **A content security policy.** Its `script-src` has to allow that script: `'self'` does.

If the script can't load, the app logs a warning that says so (event id 1102), and
[the other outputs carry on](output.md#when-the-browser-console-script-cant-load).

Settings are read from configuration the same way as before - pass the section, like
`AddWhyDidYouRender(builder.Configuration.GetSection("WhyDidYouRender"))`. On Server, 4.0 also follows the
configuration when it reloads.

## One entry per render

3.x wrote an entry each time `OnInitialized`, `OnParametersSet`, `StateHasChanged` or `OnAfterRender` ran. A
component's first render was up to three entries, and a render its parent asked for up to two. 4.0 writes one entry per
render, so expect fewer log lines and lower counts for most components. One that only renders after its own events, and
doesn't call `StateHasChanged`, already had one entry for each of those renders.

- **Frequent renders:** 3.x counted those entries, and 4.0 counts renders. The same `FrequentRerenderThreshold` flags
  most components later than it did.
- **Render time:** 4.0 times the component's own `BuildRenderTree`, without its child components. 3.x stopped its clock
  before the component rendered, then repeated that number on later entries. The two can't be compared, so pick new
  limits for any alert on render time.

## An event that changes nothing is avoidable now

3.x never called the render after an event handler unnecessary. It only checked parameters and the component's own
`StateHasChanged` calls. 4.0 judges every render after the first, so a click whose handler changes nothing is avoidable,
when 4.0 can see everything the component holds. If you mean to render anyway, call `StateHasChangedIntentionally()` in
the handler.

3.x also logged every render as information. 4.0 logs avoidable and frequent ones as warnings, so an app that alerts on
warnings may start to.

## A parent re-rendering a child with the same values is avoidable now

3.x called a child's render necessary whenever its parent's render caused it, as long as no parameter value changed.
But that's exactly the render `ShouldRender` exists to skip! So 4.0 calls it avoidable when it can see everything the
child holds, and says so: "the parent re-rendered and passed the same values". When a parameter is a mutable object or
a new `RenderFragment`, or the child has an injected service or a field 4.0 can't see inside, it says "can't tell"
instead.

## More renders say "can't tell"

3.x called a render unnecessary whenever none of the values it compared had changed, even when it couldn't see inside
them. 4.0 only calls a render avoidable when it can see everything in the component that could have changed. When it
can't, the verdict is "can't tell", and the report names what it couldn't see. Whether the component or its parent
asked for the render, expect "can't tell" when nothing 4.0 compares changed and the component has:

- a field or parameter holding a mutable object, like a list that isn't marked
  `[TrackState(TrackCollectionContents = true)]`;
- any field that isn't `readonly`, when state tracking is off;
- an injected service, other than ones that never hold what a component shows, like `ILogger` and `IJSRuntime`.

[How it works](how-it-works.md#what-makes-it-say-cant-tell) goes into more detail, and says how to get a verdict instead:
immutable records (`sealed`, for one inside another), collection tracking, and `[IgnoreState]` on whatever doesn't
change what the component shows.

## `[TrackState]` on a collection parameter

In 3.x, `[TrackState]` alone on a collection parameter compared the items when the parent passed a new collection. In
4.0, ask for that with `[TrackState(TrackCollectionContents = true)]`. Without it, a new list with the same items is a
change, and the render is necessary. With it, a new list with the same items is unchanged, as long as the tracker can see
all of it. [How it works](how-it-works.md#what-makes-it-say-cant-tell) lists the collections where it can't, like one with
mutable items or more than 1,000 of them.

`MaxComparisonDepth = 0` now means "by reference", even with `TrackCollectionContents = true`. For collections, 3.x
treated `0` as `1` and compared the items. To compare the items, remove the `0` and set
`TrackCollectionContents = true`.

## Output names and formats changed

| What | 3.x | 4.0 |
| --- | --- | --- |
| Log category for renders | `Blazor.WhyDidYouRender.Logging.ServerWhyDidYouRenderLogger` | `Blazor.WhyDidYouRender.Renders` |
| Log level of a render | information | warning when it's avoidable or frequent, information otherwise |
| Browser console group | open for an unnecessary render, with a `console.warn` in it; collapsed for the rest, with a `console.warn` when frequent | always collapsed, or one line at `Minimal` verbosity. An avoidable or frequent one has a `console.warn` in it, so [the console's level filter](output.md#browser-console) finds it |
| Log category for the library's own problems | the same as renders | `Blazor.WhyDidYouRender` |
| Render counter | `wdyrl.renders` | `blazor.whydidyourender.renders`, tagged with the verdict |
| Unnecessary render counter | `wdyrl.rerenders.unnecessary` | none: filter `blazor.whydidyourender.renders` on `whydidyourender.verdict` = `avoidable` |
| Render time | `wdyrl.render.duration.ms`, in milliseconds | `blazor.whydidyourender.render.duration`, in seconds |
| Spans | [one per entry](#one-entry-per-render), on whatever trace was running | opt-in through `OpenTelemetrySpans`, each its own trace linked to the one that was running |
| Log activities (`WhyDidYouRender.Debug` and so on) | one per library log message | none: the library logs through `ILogger` |
| Session id | in WebAssembly, `wasm-` and a GUID. On Server, `server-` and a GUID kept in the HTTP session, or the request's `TraceIdentifier` when the session couldn't be used. With no request, a new GUID for every entry | eight random hex characters, one per circuit, SSR request, WebAssembly app or MAUI WebView, from `IRenderTrackingSession.Id`. It's only for display. |

The meter and activity source are still called `Blazor.WhyDidYouRender`, so your OpenTelemetry registration doesn't
change. The log line wording and the browser console layout are new too, and [output.md](output.md) shows both.

### Telemetry tags and log fields

No 3.x metric, tag or log field keeps its name, so a dashboard or alert that isn't updated finds nothing, and
doesn't say so. On metrics, the 3.x tags had no prefix (`component`). On spans and in log scopes they had one
(`wdyrl.component`). In 4.0 the log fields are on the entry itself: `Component`, `RenderNumber`, `Verdict`, `Details`
and `SessionId`.

| 3.x | Was on | 4.0 metrics and spans | 4.0 log entries |
| --- | --- | --- | --- |
| `component` | metrics, spans, logs | `whydidyourender.component`, now with generic arguments | `Component` |
| `method` | metrics, spans, logs | `whydidyourender.trigger`: what asked for the render, not which method ran | in `Details` |
| `unnecessary` | metrics, spans, logs | `whydidyourender.verdict` = `avoidable` | `Verdict` = `avoidable` |
| `frequent` | metrics, spans, logs | none: use the rate of `blazor.whydidyourender.renders` | in `Details` |
| `reason` | metrics, spans, logs | none | in `Details` |
| `batched` | metrics, spans | none | in `Details`: `3 StateHasChanged → 1 render` |
| `statehaschanged.call.count` | spans | none | in `Details` |
| `first_render` | spans | `whydidyourender.verdict` = `first_render` | `Verdict` = `first render` |
| `duration.ms` | spans, logs | `blazor.whydidyourender.render.duration`, and the span's own duration | in `Details` |
| `component.type` | spans | none: the namespace isn't recorded | none |
| `state.change.count` | spans | none | none: `Verbose` lists the changes in `Details` |
| `correlationId` | spans, logs | `whydidyourender.session`, on spans. It isn't the id you set with `SetCorrelationId`. | `SessionId` |
| `event` | spans, logs | none: the span is still called `WhyDidYouRender.Render` | event id 2000 |
| `timestamp` | logs | none | the entry's own time |

`Details` is text to read, not to filter on, and it's empty at `Minimal` verbosity. [output.md](output.md#opentelemetry)
lists every value the 4.0 tags can have.

In a dashboard or alert:

- **Metrics:** change the names and the tags. For unnecessary renders, count `blazor.whydidyourender.renders` where
  `whydidyourender.verdict` is `avoidable`. Render time is in seconds.
- **Logs:** change the category, and filter on `Verdict` instead of `wdyrl.unnecessary`.
- **Traces:** set `OpenTelemetrySpans` first, or there are no spans at all.

## Settings that do nothing

These 3.x settings still load from code and configuration files, but 4.0 doesn't read them. If any of them is set to
something other than its default, the app logs one warning that names them. They're removed in 5.0.

| Setting | What to do instead |
| --- | --- |
| `EnableOtelLogs` | Nothing. Render logs go through `ILogger` whenever `Output` includes `Console`. |
| `IncludeSessionInfo` | Nothing. Every render shows its session id. |
| `LogOnlyWhenParametersChange` | Nothing. Every render is reported once, with its verdict. |
| `HighlightUnnecessaryRerenders` | Nothing. The browser console always colors each render by its verdict. |
| `LogStateChanges`, `LogDetailedStateChanges` | Use `Verbosity`. |
| `MaxStateComparisonDepth` | Nothing. [What it compares](how-it-works.md#what-it-compares) says how each kind of field is compared. |
| `EnableCollectionContentTracking` | Put `[TrackState(TrackCollectionContents = true)]` on each collection field. |
| `StateSnapshotCleanupIntervalMinutes`, `MaxStateSnapshotAgeMinutes`, `MaxTrackedComponents` | Nothing. Each component keeps its own state, which goes away when the component does. |
| `MinimumLogLevel` | Set the level of the `Blazor.WhyDidYouRender.Renders` log category. That only filters `ILogger`, not OpenTelemetry or the browser console. [Fewer log lines](configuration.md#fewer-log-lines) says how on each hosting model. To see less in the browser console, use [its level filter](output.md#browser-console), or leave `BrowserConsole` out of `Output`. |
| `EnableStructuredLogging`, `EnableCorrelationIds` | Nothing. Logs are structured, and the session id ties a user's renders together. |
| `ComponentWhitelist` | Use `IncludeComponents`. |
| `IncludeUserInfo`, `IncludeClientInfo`, `EnableSecurityMode` | Nothing. 4.0 never looks up who the user is or what their browser is. It does print your components' values, which can hold user data, so a server outside Development keeps them out of the browser console: see [Privacy](configuration.md#privacy). |
| `TrackDuringPrerendering`, `TrackDuringHydration` | Nothing. Prerendered renders are logged on the server and never sent to the browser. |
| `MaxConcurrentSessions`, `SessionCleanupIntervalMinutes` | Nothing. Sessions keep no data after they end. |
| `EnableErrorTracking`, `MaxErrorHistorySize`, `ErrorCleanupIntervalMinutes` | Nothing. The library's own problems are logged under the `Blazor.WhyDidYouRender` category. |
| `AutoDetectEnvironment`, `ForceHostingModel` | Nothing. Tracking works the same on every hosting model. |

`BlazorHostingModel` and `Blazor.WhyDidYouRender.Logging.LogLevel` were only used by these settings, so they're
obsolete too.

## Settings that moved

These still work in 4.0, but each one has a replacement. If any of them is in use, the app logs one warning that names
them. They're removed in 5.0.

| 3.x | 4.0 |
| --- | --- |
| `EnableOpenTelemetry = true` | `Output \|= TrackingOutput.OpenTelemetry`, or `"Output": "Console, OpenTelemetry"` in configuration. |
| `EnableOtelTraces = true` | `OpenTelemetrySpans = TelemetrySpans.All`, or `Avoidable` for fewer spans. |
| `Output = TrackingOutput.Logger` | `TrackingOutput.Console`, which writes through `ILogger`. |
| `AutoTrackSimpleTypes` | `AutoTrackFields`. It compares every field that isn't `readonly`, not only simple types. |
| `DetectUnnecessaryRerenders` | `DetectAvoidableRenders`. |
| `MaxParameterChangesToLog` | `MaxChangesListed`. It counts field changes too. |

Spans are opt-in in 4.0, so `EnableOtelTraces` defaults to `false` now. Setting it to `true`
leaves `Avoidable` as it is. If code sets both, the last assignment wins. If a configuration section has both,
`OpenTelemetrySpans` wins, whatever order they're in.

The last three only changed names, in code and in configuration files. If configuration has both the old and the new
name, the new one wins, whatever order they're in. An old name set to the value the setting already has, like its
default, changes nothing, so the warning doesn't name it. Remove it before 5.0 anyway.

`[StateTrackingOptions(AutoTrackSimpleTypes = ...)]`, which overrides that setting for one component, is `AutoTrackFields`
now too. The old name works until 5.0. The compiler warns about it, but the app doesn't.

## Validate and AdaptForEnvironment

4.0 checks the settings itself, on every hosting model. With
[ones that can't mean anything](configuration.md#settings-that-cant-mean-anything), a Server app fails to start, and in
WebAssembly and MAUI tracking switches off. So these `WhyDidYouRenderConfig` methods are obsolete, and removed in 5.0:

- `Validate` and `ValidateAndThrow` return or throw 4.0's errors. The hosting model you pass doesn't matter.
- `AdaptForEnvironment` does nothing and returns `false`. 4.0 already avoids printing renders twice in WebAssembly
  on its own.
- `GetConfigurationSummary` returns the main settings by name.

## Attribute properties that do nothing

These attribute properties still compile, but 4.0 doesn't read them. They're removed in 5.0.

| Property | What happens in 4.0 |
| --- | --- |
| `[TrackState(UseCustomComparer = ...)]` | A value with `[TrackState]` is compared with its own `Equals` and, if its type is immutable, field by field as well. |
| `[IgnoreState(LogExclusion = ...)]`, `[IgnoreStateTracking(LogExclusion = ...)]` | Ignored fields and components are never logged. |
| `[IgnoreState(ApplyToInheritedClasses = ...)]`, `[IgnoreStateTracking(ApplyToInheritedClasses = ...)]` | The attribute applies in every derived class. |
| `[StateTrackingOptions(LogStateChanges = ...)]` | Use the `Verbosity` setting. |
| `[StateTrackingOptions(MaxComparisonDepth = ...)]` | [What it compares](how-it-works.md#what-it-compares) says how each kind of field is compared. |

## AddWhyDidYouRenderAspire

`services.AddWhyDidYouRenderAspire()` from `Blazor.WhyDidYouRender.Aspire` still works in 4.0: it turns on
OpenTelemetry output with a span for every render, like it did in 3.x, unless you set `EnableOtelTraces` to `false` or
set `OpenTelemetrySpans`. It's obsolete, though, and removed in 5.0. Use this instead:

```csharp
using Blazor.WhyDidYouRender.Aspire;

builder.AddWhyDidYouRenderTelemetry();          // or builder.Services.AddWhyDidYouRenderTelemetry()
```

Spans are opt-in in 4.0, so set `OpenTelemetrySpans` to `Avoidable` or `All` to get them. The package's README says
[what the call does](../src/Blazor.WhyDidYouRender.Aspire/README.md#set-it-up), and when metrics in WebAssembly need
`<MetricsSupport>true</MetricsSupport>` in the project file. If the app builds its tracer or meter provider itself, use
`AddWhyDidYouRenderInstrumentation()`
[on the provider](../src/Blazor.WhyDidYouRender.Aspire/README.md#your-own-opentelemetry-setup) instead.

## Namespaces that are gone

Nothing public is left in these 3.x namespaces, so a `using` line for one stops the build with `CS0234`, even in a file
that uses nothing from it. Delete those lines, and the `@using` ones in `.razor` files. Check `_Imports.razor` too.

- `Blazor.WhyDidYouRender.Abstractions`
- `Blazor.WhyDidYouRender.Core.StateTracking`
- `Blazor.WhyDidYouRender.Helpers`
- `Blazor.WhyDidYouRender.Records`
- `Blazor.WhyDidYouRender.Records.StateTracking`
- `Blazor.WhyDidYouRender.Services`

`Blazor.WhyDidYouRender.Core` and `Blazor.WhyDidYouRender.Logging` still compile, but only because each holds one
obsolete type: `RenderTrackerService` and `LogLevel`. Both namespaces are gone in 5.0, so once a file no longer uses
that type, delete its `using` line too.

## Removed types

These public types were internal plumbing, so 4.0 removes them without an obsolete step first.

3.x also registered some of them as services. If you injected one, this is what to use now:

| 3.x service | 4.0 |
| --- | --- |
| `ISessionContextService` | `IRenderTrackingSession`, in the `Blazor.WhyDidYouRender` namespace. Its `Id` replaces `GetSessionId()`, but only for display: it's eight random hex characters, so it isn't unique enough to use as a key, and there's a new one for each circuit, static request or app. It's scoped, so a singleton can't inject it. If you only register WhyDidYouRender in development, don't inject it in a component either: [get it with `GetService`](getting-started.md#only-in-development), from a provider marked `[Inject, IgnoreState]` if the component is tracked. |
| `IErrorTracker` | `ILogger<T>` for your own errors. The library's own problems are logged under the `Blazor.WhyDidYouRender` category, and 4.0 keeps no list of them to read back. |
| `IWhyDidYouRenderLogger` | `ILogger<T>` for your own messages. 4.0 logs the renders itself. |
| `IBrowserConsoleLogger`, `BrowserConsoleLogger` | `IJSRuntime` for your own messages, like `JS.InvokeVoidAsync("console.log", message)`. 4.0 writes the renders itself. |
| `IHostingEnvironmentDetector` | `OperatingSystem.IsBrowser()`, which is true in WebAssembly. |
| `ParameterChangeDetector`, `PerformanceTracker` | Nothing. 4.0 reports what changed and how long each render took. |

The full list:

**Replaced by the 4.0 tracker:**
`AspireWhyDidYouRenderLogger`, `BrowserConsoleLogger`, `CacheConfiguration`, `CacheEntry`, `CacheInfo`,
`CacheStatistics`, `CollectionComparisonStrategy`, `ComparisonStrategy`, `CompositeWhyDidYouRenderLogger`,
`ConsoleWhyDidYouRenderLogger`, `EnhancedUnnecessaryRerenderStatistics`, `ErrorSeverity`, `ErrorStatistics`,
`FieldChangeType`, `FieldComparisonResult`, `FieldTrackingInfo`, `HostingEnvironmentDetector`,
`IBrowserConsoleLogger`, `IErrorTracker`, `IHostingEnvironmentDetector`, `ISessionContextService`,
`IWhyDidYouRenderLogger`, `LazyStateTrackingProvider`, `LogLevelExtensions`, `ObjectPool<T>`,
`OperationMetrics`, `OperationTiming`, `OptimizedSnapshotStorage`, `OverallPerformanceStatistics`,
`ParameterChangeDetector`, `PerformanceMetrics`, `PerformanceSummary`, `PerformanceTracker`,
`ReferenceComparisonStrategy`, `RenderEvent`, `RenderFrequencyTracker`, `RenderStatistics`, `SafeExecutor`,
`ServerErrorTracker`, `ServerSessionContextService`, `ServerWhyDidYouRenderLogger`,
`SimpleValueComparisonStrategy`, `StateChange`, `StateChangeType`, `StateComparer`, `StateComparisonResult`,
`StateFieldAnalyzer`, `StateFieldCache`, `StateFieldMetadata`, `StateSnapshot`, `StateSnapshotManager`,
`StateTrackingDiagnostics`, `StateTrackingInfo`, `StateTrackingPerformanceMonitor`, `StorageConfiguration`,
`StorageInfo`, `StorageStatistics`, `TrackingError`, `TrackingStrategy`, `TrackingStrategyExtensions`,
`TypeHelper`, `UnnecessaryRerenderDetector`, `UnnecessaryRerenderStatistics`, `WasmErrorTracker`,
`WasmSessionContextService`, `WasmWhyDidYouRenderLogger`, `WhyDidYouRenderLoggerBase`.

**Never called by anything:**
`AlertSeverity`, `AlertType`, `AttributeSummary`, `BenchmarkResults`, `ComponentKey`, `ComponentTrackingInfo`,
`ComprehensiveStressTestResults`, `HealthSeverity`, `MemoryHealthStatus`, `MemoryInfo`,
`MemoryManagementConfiguration`, `MemoryUsageResults`, `MemoryUsageStatistics`, `PerformanceAlert`,
`PerformanceThresholds`, `SessionContext`, `StateChangeResult`, `StateTrackingStressTester`,
`StressTestConfiguration`, `StressTestResult`, `TestComponent`, `ThreadSafeSnapshotEntry`,
`ThreadSafeStateTracker`, `ThreadingConfiguration`, `ThreadingHealthSeverity`,
`ThreadingHealthSeverityExtensions`, `ThreadingHealthStatus`, `ThreadingInfo`, `ThreadingStatistics`.
