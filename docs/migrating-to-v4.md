# Migrating to 4.0

> This guide is a stub. It's finished for the 4.0.0 release. Until then it lists what changed, so that the
> messages on obsolete members have somewhere to point.

4.0 rebuilds how renders are tracked. For most apps, migrating means two things:

1. Keep calling `AddWhyDidYouRender(...)`, and delete every `Initialize...` call.
2. Keep inheriting from `TrackedComponentBase`.

## Remove the Initialize calls

`AddWhyDidYouRender` does all of the setup now, on every hosting model. These calls still compile, but they
do nothing, and they're deleted in 5.0:

- `InitializeSSRServices`
- `InitializeAsync`
- `InitializeServerAsync`
- `InitializeWasmAsync`
- `InitializeWhyDidYouRenderAsync`

## `RenderTrackerService` is gone

v3 kept every component's state in one static `RenderTrackerService.Instance`. In 4.0, each tracked component
has its own `ComponentRenderTracker`. Renders are reported through `ILogger` (category
`Blazor.WhyDidYouRender.Renders`), OpenTelemetry and the browser console.

Code that used `RenderTrackerService` no longer compiles. A component that can't inherit from
`TrackedComponentBase`, because it already inherits from a component library's base class, can host a
`ComponentRenderTracker` itself. Its XML docs show the three calls that takes.

## `IHttpContextAccessor` is no longer registered for you

v3's `AddWhyDidYouRender` called `AddHttpContextAccessor()`. 4.0 doesn't use `HttpContext` at all. If your app
relied on the library registering it, add `builder.Services.AddHttpContextAccessor()` yourself.

## A parent re-rendering a child with the same values is avoidable now

3.x called a child's render necessary whenever its parent's render caused it, as long as no parameter value
changed. That's exactly the render `ShouldRender` exists to skip, so 4.0 calls it avoidable when it can see every
parameter, and says so: "the parent re-rendered and passed the same values". Expect more avoidable renders than
3.x reported. When a parameter is a mutable object or a `RenderFragment`, 4.0 says "can't tell" instead.

## Output names and formats changed

| What | 3.x | 4.0 |
| --- | --- | --- |
| Log category for renders | `Blazor.WhyDidYouRender.Logging.ServerWhyDidYouRenderLogger` | `Blazor.WhyDidYouRender.Renders` |
| Log category for the library's own problems | the same as renders | `Blazor.WhyDidYouRender` |
| Render counter | `wdyrl.renders` | `blazor.whydidyourender.renders`, tagged with the verdict |
| Unnecessary render counter | `wdyrl.rerenders.unnecessary` | none: filter `blazor.whydidyourender.renders` on `whydidyourender.verdict` = `avoidable` |
| Render time | `wdyrl.render.duration.ms`, in milliseconds | `blazor.whydidyourender.render.duration`, in seconds |
| Spans | one per render, on whatever trace was running | opt-in through `OpenTelemetrySpans`, each its own trace linked to the one that was running |
| Log activities (`WhyDidYouRender.Debug` and so on) | one per library log message | none: the library logs through `ILogger` |

The meter and activity source are still called `Blazor.WhyDidYouRender`, so the OpenTelemetry registration doesn't
change. The log line wording and the browser console layout are new too; [output.md](output.md) shows both.

## Settings that do nothing

These 3.x settings still load from code and configuration files, but 4.0 doesn't read them. If any of them is
set to something other than its default, the app logs one warning at startup that names them. They're removed in
5.0.

| Setting | What to do instead |
| --- | --- |
| `EnableOtelLogs` | Nothing. Render logs go through `ILogger` whenever `Output` includes `Console`. |
| `IncludeSessionInfo` | Nothing. Every render shows its session id. |
| `LogOnlyWhenParametersChange` | Nothing. Every render is reported once, with its verdict. |
| `HighlightUnnecessaryRerenders` | Nothing. The browser console always colors each render by its verdict. |
| `LogStateChanges`, `LogDetailedStateChanges` | Use `Verbosity`. |
| `MaxStateComparisonDepth` | Nothing. Values are compared one level deep. |
| `EnableCollectionContentTracking` | Put `[TrackState(TrackCollectionContents = true)]` on each collection field. |
| `StateSnapshotCleanupIntervalMinutes`, `MaxStateSnapshotAgeMinutes`, `MaxTrackedComponents` | Nothing. Each component keeps its own state, which goes when the component does. |
| `MinimumLogLevel` | Set the level of the `Blazor.WhyDidYouRender.Renders` log category, under `Logging:LogLevel` in `appsettings.json` for example. |
| `EnableStructuredLogging`, `EnableCorrelationIds` | Nothing. Logs are structured, and the session id ties a user's renders together. |
| `ComponentWhitelist` | Use `IncludeComponents`. |
| `IncludeUserInfo`, `IncludeClientInfo`, `EnableSecurityMode` | Nothing. 4.0 never collects user or client information. |
| `TrackDuringPrerendering`, `TrackDuringHydration` | Nothing. Prerendered renders are logged on the server and never sent to the browser. |
| `MaxConcurrentSessions`, `SessionCleanupIntervalMinutes` | Nothing. Sessions keep no data after they end. |
| `EnableErrorTracking`, `MaxErrorHistorySize`, `ErrorCleanupIntervalMinutes` | Nothing. The library's own problems are logged once each, under the `Blazor.WhyDidYouRender` category. |
| `AutoDetectEnvironment`, `ForceHostingModel` | Nothing. Tracking works the same on every hosting model. |

`BlazorHostingModel` and `Blazor.WhyDidYouRender.Logging.LogLevel` were only used by these settings, so they're
obsolete too.

## Settings that moved

These still work in 4.0, but each has a replacement. If any of them is in use, the app logs one warning at
startup that names them. They're removed in 5.0.

| 3.x | 4.0 |
| --- | --- |
| `EnableOpenTelemetry = true` | `Output \|= TrackingOutput.OpenTelemetry`, or `"Output": "Console, OpenTelemetry"` in configuration. |
| `EnableOtelTraces = true` | `OpenTelemetrySpans = TelemetrySpans.All`, or `Avoidable` for fewer spans. |
| `Output = TrackingOutput.Logger` | `TrackingOutput.Console`, which writes through `ILogger`. |

Spans are opt-in in 4.0, so `EnableOtelTraces` now defaults to `false`. When both are set, `OpenTelemetrySpans`
wins.

## Validate and AdaptForEnvironment

4.0 checks the settings itself when the app starts, on every hosting model. A Server app with settings that can't
mean anything (a negative count, a threshold that isn't a number) fails to start and says which setting is wrong.
In WebAssembly and MAUI, tracking switches off and the reason is logged. So these `WhyDidYouRenderConfig` methods
are obsolete, and removed in 5.0:

- `Validate` and `ValidateAndThrow` return or throw 4.0's errors. The hosting model you pass doesn't matter.
- `AdaptForEnvironment` does nothing and returns `false`. 4.0 avoids printing renders twice in WebAssembly by
  itself.
- `GetConfigurationSummary` returns the main settings by name.

## Attribute properties that do nothing

These attribute properties still compile, but 4.0 doesn't read them. They're removed in 5.0.

| Property | What happens in 4.0 |
| --- | --- |
| `[TrackState(UseCustomComparer = ...)]` | A value with `[TrackState]` is compared with its own `Equals`. |
| `[IgnoreState(LogExclusion = ...)]`, `[IgnoreStateTracking(LogExclusion = ...)]` | Ignored fields and components are never logged. |
| `[IgnoreState(ApplyToInheritedClasses = ...)]`, `[IgnoreStateTracking(ApplyToInheritedClasses = ...)]` | The attribute applies in every derived class. |
| `[StateTrackingOptions(LogStateChanges = ...)]` | Use the `Verbosity` setting. |
| `[StateTrackingOptions(MaxComparisonDepth = ...)]` | Values are compared one level deep. |

## AddWhyDidYouRenderAspire

`services.AddWhyDidYouRenderAspire()` from `Blazor.WhyDidYouRender.Aspire` still works in 4.0: it turns on
OpenTelemetry output with a span for every render, as in 3.x. It's obsolete, and removed in 5.0. Use this instead:

```csharp
builder.AddWhyDidYouRenderTelemetry();          // or builder.Services.AddWhyDidYouRenderTelemetry()
```

It adds WhyDidYouRender if the app hasn't, keeps its OpenTelemetry output on whatever `Output` says, and adds its
source and meter to the tracing and metrics the app sets up with `services.AddOpenTelemetry()`, as the Aspire
service defaults do. Spans are opt-in in 4.0: set `OpenTelemetrySpans` to `Avoidable` or `All` to get them. For an
OpenTelemetry setup the app builds itself, `AddWhyDidYouRenderInstrumentation()` adds WhyDidYouRender to a
`TracerProviderBuilder` or a `MeterProviderBuilder`.

## Removed types

These public types were internal plumbing. 4.0 removes them without an obsolete step.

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
