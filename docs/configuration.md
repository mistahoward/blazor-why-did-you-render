# Configuration

Every setting has a default that works, so `AddWhyDidYouRender()` with nothing else is a complete setup. Pass
settings in code, read them from a configuration section, or both. What the code sets wins:

```csharp
builder.Services.AddWhyDidYouRender(builder.Configuration.GetSection("WhyDidYouRender"), config =>
{
    config.Verbosity = TrackingVerbosity.Verbose;
});
```

```json
{
  "WhyDidYouRender": {
    "Output": "Console, BrowserConsole",
    "ExcludeComponents": ["*Layout", "NavMenu"]
  }
}
```

On Server, settings read from configuration follow it when it reloads, so you can turn tracking off or change the
output without a restart. WebAssembly and MAUI read their settings once, at startup.

## Settings

| Setting | Default | What it does |
| --- | --- | --- |
| `Enabled` | `true` | Turns tracking on and off. When it's turned back on, each component's next render is reported as a first render: a new baseline. |
| `Output` | `Both` | Where renders go: `Console` (through `ILogger`), `BrowserConsole` (the user's own browser console), `OpenTelemetry`, any mix of them, or `None`. `Both` is `Console` and `BrowserConsole`. In configuration, separate them with commas: `"Console, OpenTelemetry"`. In WebAssembly `ILogger` already writes to the browser console, so `Both` writes there once. |
| `Verbosity` | `Normal` | How much each render says. `Minimal` is the verdict alone, one line in the browser console. `Normal` adds why, what asked for the render and how long it took, and the browser console adds a table of the changes. `Verbose` also lists the changes, with their values, in each log line. |
| `TrackParameterChanges` | `true` | Compares the parameters a component receives with the ones it had, and watches them between renders for values the component sets itself. With it off, renders the parent asks for, and events in a component that has parameters, get "can't tell". |
| `EnableStateTracking` | `true` | Compares the component's fields between renders. With it off, renders the component asks for itself (events, `StateHasChanged`) are never called avoidable. |
| `AutoTrackSimpleTypes` | `true` | Tracks every field and auto-property that isn't `readonly`, without `[TrackState]`: simple types by value, everything else by reference. Despite the name, it isn't only simple types. With it off, only `[TrackState]` members are compared. |
| `TrackInheritedFields` | `true` | Includes fields declared in the component's base classes, up to `TrackedComponentBase`. |
| `MaxTrackedFieldsPerComponent` | `50` | The most fields compared per component. `[TrackState]` members come first. Fields past the limit aren't compared, so they make the component's own renders "can't tell". |
| `IncludeInStateTracking` | none | Component names whose fields are compared. When it's set, other components' fields aren't. |
| `ExcludeFromStateTracking` | none | Component names whose fields are never compared. Their parameters still are. |
| `IncludeComponents` | none | Component class names to track. When it's set, nothing else is tracked. |
| `ExcludeComponents` | none | Component class names never tracked. |
| `IncludeNamespaces` | none | Full type names, namespace included, to track: `MyApp.Orders.*`. When it's set, nothing else is tracked. |
| `ExcludeNamespaces` | none | Full type names never tracked. |
| `DetectUnnecessaryRerenders` | `true` | Calls renders avoidable. With it off, a render that would have been avoidable is "can't tell", with the reason "avoidable-render detection is off". |
| `FrequentRerenderThreshold` | `5` | Renders per second, per component, above which a render is flagged as frequent: it logs as a warning and says how many renders there were in the last second. `0` turns the flag off. |
| `TrackPerformance` | `true` | Times each render's `BuildRenderTree`. With it off, renders have no time, and there's no render-time metric. |
| `MaxParameterChangesToLog` | `10` | How many changes, parameters and fields together, each render lists. The rest are counted: "…and 3 more". |
| `OpenTelemetrySpans` | `None` | Which renders get a span when `Output` includes `OpenTelemetry`: `None`, `Avoidable` or `All`. Each span is its own trace, linked to whatever was running when the render happened. |
| `EnableOtelMetrics` | `true` | Records the render metrics when `Output` includes `OpenTelemetry`. Turn it off to get spans only. |

### Name patterns

The include and exclude lists take names with `*` for any run of characters, matched case-insensitively against
the whole name: `Counter`, `*Layout`, `Grid*`. Component names are class names; a generic `Grid<T>` is ``Grid`1``, so
`Grid*` matches it. The state-tracking lists also match full type names. When a component matches an include list
and an exclude list, the exclusion wins.

### Settings that can't mean anything

A negative `MaxTrackedFieldsPerComponent` or `MaxParameterChangesToLog`, a `FrequentRerenderThreshold` below zero or
not a number, and an `OpenTelemetrySpans` value that doesn't exist are errors. A Server app with one of them stops at
startup and says which. In WebAssembly and MAUI, tracking switches off and logs why. If a reload brings one in, the
previous settings stay.

Settings that are allowed but probably not what you meant get one warning at startup: `Output` set to `None` while
tracking is on, and `EnableStateTracking` off.

3.x settings still load, but most do nothing. The [migration guide](migrating-to-v4.md#settings-that-do-nothing)
lists them.

## Attributes

### `[TrackState]`

On a field or property: always compare it, ahead of `MaxTrackedFieldsPerComponent`, even with `AutoTrackSimpleTypes`
off. It's compared by value, with the type's own `Equals`, so a new record with the same values isn't a change.

- `MaxComparisonDepth = 0` compares it by reference instead: only a new instance is a change.
- `TrackCollectionContents = true` copies the collection's elements at every render and compares the copies, so
  items added, removed or replaced in place are changes. It copies up to 1,000 elements. It works on lists, arrays,
  sets and dictionaries, not on lazy sequences such as an `IQueryable`, which it never enumerates.
- `Description` is a note for whoever reads the code. WhyDidYouRender doesn't show it.

It also works on a computed property with no backing field (it reads the getter), and on a `[Parameter]`.

### `[IgnoreState]`

On a field, property or parameter: leave it out. The tracker doesn't compare it, and doesn't count it as something
it can't see. Use it for members that don't change what the component shows, such as a cache or a cancellation
token source.

On an `[Inject]` property, it says the service doesn't change what the component shows, so it doesn't make the
component's own renders "can't tell". An `@inject` directive can't take an attribute, so declare the service in
`@code` instead:

```razor
@code {
    [Inject, IgnoreState]
    private NavigationManager Navigation { get; set; } = default!;
}
```

`Reason` is a note for whoever reads the code.

### `[IgnoreStateTracking]`

On a component class: don't compare its fields. Its parameters are still compared, and its renders still reported.

### `[StateTrackingOptions]`

On a component class, to change the state-tracking settings for that component alone: `EnableStateTracking`,
`AutoTrackSimpleTypes`, `TrackInheritedFields` and `MaxFields` (`-1`, the default, uses `MaxTrackedFieldsPerComponent`).
When the attribute is there, all of its `true`/`false` values apply, including the ones you didn't set, which are
`true`. `Description` is a note for whoever reads the code.

```csharp
[StateTrackingOptions(MaxFields = 10, TrackInheritedFields = false)]
public partial class OrderGrid : TrackedComponentBase
```
