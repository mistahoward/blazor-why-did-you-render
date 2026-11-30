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
