# Configuration

Every setting has a default that works, so `AddWhyDidYouRender()` on its own is a complete setup. If you do want to
change something, pass settings in code, read them from a configuration section, or both. When they disagree, the
code wins:

```csharp
using Blazor.WhyDidYouRender.Configuration;
using Blazor.WhyDidYouRender.Extensions;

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

On Server, settings read from configuration follow along when it reloads, so you can turn tracking off or change the
output without a restart. A reload that leaves WhyDidYouRender's settings as they were, because another key in the
file changed, changes nothing. WebAssembly and MAUI read their settings once, at startup.

## Settings

| Setting | Default | What it does |
| --- | --- | --- |
| `Enabled` | `true` | Turns tracking on and off. When it's turned back on, each component's next render is reported as a first render: a fresh baseline. |
| `Output` | `Both` | Where renders go: `Console` (`ILogger`, so wherever your app's logging goes, not only a console), `BrowserConsole` (the user's own browser console), `OpenTelemetry`, any mix of them, or `None`. `Both` is `Console` and `BrowserConsole`. In configuration, separate them with commas: `"Console, OpenTelemetry"`. In WebAssembly `ILogger` already writes to the browser console, so `Both` only writes there once: through the browser console script, or through `ILogger` if [the script can't load](output.md#when-the-browser-console-script-cant-load). |
| `AllowBrowserConsoleOutsideDevelopment` | `false` | Lets a server outside the Development environment write to the browser console. With it off there, `Output`'s `BrowserConsole` part is ignored. `ILogger`, OpenTelemetry, WebAssembly and MAUI Hybrid aren't affected. See [Privacy](#privacy). |
| `Verbosity` | `Normal` | How much each render says. `Minimal` is just the verdict, one line in the browser console. `Normal` adds why, what asked for the render and how long it took, and the browser console adds a table of the changes. `Verbose` also lists the changes, with their values, in each log line. |
| `TrackParameterChanges` | `true` | Compares the parameters a component receives with the ones it had, and watches them between renders for values the component sets itself. With it off, a render is "can't tell" whenever the parent asked for it, or the component has a parameter that [counts as unseen](how-it-works.md#what-makes-it-say-cant-tell), unless a field changed or the render was marked intentional. |
| `EnableStateTracking` | `true` | Compares the component's fields between renders. With it off, a render is "can't tell" whenever the component has a field that could have changed, unless a parameter changed or the render was marked intentional. |
| `AutoTrackFields` | `true` | Tracks every field and auto-property that isn't `readonly`, without needing `[TrackState]`: simple values and structs, tuples included, by value, and [other objects by reference](how-it-works.md#what-it-compares). With it off, only `[TrackState]` members are compared. |
| `TrackInheritedFields` | `true` | Includes fields declared in the component's base classes, up to `TrackedComponentBase` or `ComponentBase`. With it off, only the ones marked `[TrackState]` are compared. The others can still change, so a component that has any gets "can't tell" instead of avoidable. |
| `MaxTrackedFieldsPerComponent` | `50` | The most fields compared per component. `[TrackState]` members go first. Fields past the limit aren't compared, so a component that has any gets "can't tell" instead of avoidable. |
| `IncludeInStateTracking` | none | Component names whose fields are compared. When it's set, other components' fields aren't. |
| `ExcludeFromStateTracking` | none | Component names whose fields are never compared. Their parameters still are. |
| `IncludeComponents` | none | Component class names to track. When it's set, nothing else is tracked. |
| `ExcludeComponents` | none | Component class names never tracked. |
| `IncludeNamespaces` | none | Full type names, namespace included, to track: `MyApp.Orders.*`. When it's set, nothing else is tracked. |
| `ExcludeNamespaces` | none | Full type names never tracked. |
| `DetectAvoidableRenders` | `true` | Calls renders avoidable. With it off, every render that isn't a first render or necessary is "can't tell", with the reason "avoidable-render detection is off", even if there's another reason too. |
| `FrequentRerenderThreshold` | `5` | Renders per second, per component, above which a render gets flagged as frequent: it logs as a warning and says how many renders there were in the last second. `0` turns the flag off. |
| `TrackPerformance` | `true` | Times each render's `BuildRenderTree`. With it off, renders have no time, and there's no render-time metric. |
| `MaxChangesListed` | `10` | How many changes, parameters and fields together, each render lists. The rest get counted: "…and 3 more". `0` lists none and only counts them: "3 parameters or fields not listed". |
| `OpenTelemetrySpans` | `None` | Which renders get a span when `Output` includes `OpenTelemetry`: `None`, `Avoidable` or `All`. [What it prints](output.md#opentelemetry) says what's in one. |
| `EnableOtelMetrics` | `true` | Records the render metrics when `Output` includes `OpenTelemetry`. Turn it off if you only want spans. |

### Privacy

The browser console shows each render's changes with their values, before and after, and lists the parameters even
when they didn't change: strings up to 80 characters, numbers, a record's `ToString()`. On Server those values are
server memory, and the browser console belongs to whoever is using the app, so every user could read them in their
browser's developer tools. So when the app is served by ASP.NET Core and its environment isn't Development, the browser
console stays off, and the library logs one Information message (event id 1106) saying so. `ILogger` and OpenTelemetry
still get every render, and they stay on the server.

To turn it on anyway, for a staging server only your team uses say, set `AllowBrowserConsoleOutsideDevelopment` to
`true`. Before you do, keep out the values you wouldn't show a user, like a token or someone else's data:

- **A field that doesn't change what the component shows:** mark it [`[IgnoreState]`](#ignorestate). It's never compared
  then, so this component's reports don't print its value. Don't mark a field that does, or a render that was needed can
  be called avoidable.
- **Any other field, or a parameter:** put the component in `ExcludeComponents`. Parameters are listed even with
  `[IgnoreState]`.

Either way, also exclude every tracked component the value is passed on to, since each one lists its own parameters.

WebAssembly and MAUI Hybrid aren't affected: there the values are already in the user's own browser or device.

### Fewer log lines

Renders log under the `Blazor.WhyDidYouRender.Renders` category, and the library's own messages under
`Blazor.WhyDidYouRender`. .NET matches a log level to every category that starts with its name, so a level for
`Blazor.WhyDidYouRender` covers the renders too, unless they have their own. On a server, this in `appsettings.json`
keeps the renders and silences the rest:

```json
{
  "Logging": {
    "LogLevel": {
      "Blazor.WhyDidYouRender": "None",
      "Blazor.WhyDidYouRender.Renders": "Information"
    }
  }
}
```

To silence the renders and keep the rest, set only `"Blazor.WhyDidYouRender.Renders": "None"`. With `"Warning"` there,
you only get the avoidable and frequent renders, and the warnings about `StateHasChanged` on a background thread.

WebAssembly doesn't apply the `Logging` section by itself. There, and in MAUI, set a level in code:
`builder.Logging.AddFilter("Blazor.WhyDidYouRender.Renders", LogLevel.None);`. Log levels only filter `ILogger`. For the
browser console script, WebAssembly's default, and OpenTelemetry, change `Output`.

### Name patterns

The include and exclude lists take names with `*` for any run of characters, matched against the whole name and
ignoring case: `Counter`, `*Layout`, `Grid*`. Component names are class names, and a generic `Grid<T>` is ``Grid`1``,
so `Grid*` matches it. A class nested in a generic one goes by its own name here: a component that prints as
`Grid<Person>.Row` is matched by `Row`, not by `Grid*`, though `MyApp.Grid*` in a namespace list does match it. The
state-tracking lists also match full type names. If a component matches both an include list and an exclude list, the
exclusion wins.

### Settings that can't mean anything

A negative `MaxTrackedFieldsPerComponent` or `MaxChangesListed`, a `FrequentRerenderThreshold` below zero or
not a number, and an `OpenTelemetrySpans`, `Verbosity` or `Output` value that doesn't exist are all errors. A Server
app with one of them stops at startup and tells you which. In WebAssembly and MAUI, tracking switches off and logs
why. If a reload brings one in, the previous settings stay put. With `Enabled` set to `false`, none of that happens:
the app starts, tracking stays off, and the errors are logged as a warning, so you can fix them before turning it on.

A value that can't be read at all, like `"Output": "Browser"` or a word where a number goes, stops a Server app at
startup too, even with `Enabled` set to `false`. So does an exception from your own `configure` callback. In WebAssembly
and MAUI, tracking switches off and logs an error (event id 1200) that names the setting when it can. It leaves out the
value, in case it's a secret.

If a reload brings in a value that can't be read, the previous settings stay and one warning (event id 1201) names the
setting, again without the value. If your app uses `IOptionsMonitor<WhyDidYouRenderConfig>` itself, .NET also throws:
from your own call to `IConfigurationRoot.Reload()`, and from `CurrentValue` until the value is fixed.

Settings that are allowed but probably not what you meant get a warning: tracking on with nothing written anywhere
(`Output` set to `None`, say), `OpenTelemetry` output with `EnableOtelMetrics` off and `OpenTelemetrySpans` set to
`None`, and `EnableStateTracking` off. Each one is logged once at startup (in WebAssembly and MAUI, when the first
tracked component renders), and a reload logs only the ones that are new.

3.x settings still load, but most of them don't do anything anymore. The
[migration guide](migrating-to-v4.md#settings-that-do-nothing) lists them, and the ones that
[have a new name](migrating-to-v4.md#settings-that-moved).

## Attributes

They're in `Blazor.WhyDidYouRender.Attributes`, so add `@using Blazor.WhyDidYouRender.Attributes` to your
`_Imports.razor`, or `using Blazor.WhyDidYouRender.Attributes;` to a code-behind file.

### `[TrackState]`

On a field or property: always compare it, ahead of `MaxTrackedFieldsPerComponent`, even with `AutoTrackFields`
off. It's compared by value, using the type's own `Equals` and, for an immutable type, every field as well. So a new
record with the same values isn't a change.

- `MaxComparisonDepth = 0` compares an object by reference instead, so any new instance is a change, even with
  `TrackCollectionContents = true`. Structs and tuples are still compared by value.
- `TrackCollectionContents = true` copies the collection's elements at every render, up to 1,000 of them, and compares the
  copies, so items added, removed or replaced in place all count as changes. It works on lists, arrays, sets and
  dictionaries, but not on lazy sequences like an `IQueryable`, which it never enumerates. On something that isn't a
  collection, like a record or a string, it does nothing: the value is compared as if it weren't set. Use a plain
  collection, like `List<T>`, with immutable items.
  [How it works](how-it-works.md#what-makes-it-say-cant-tell) lists the marked collections that are still "can't tell".
- `Description` is a note for whoever reads the code. WhyDidYouRender doesn't show it.

It also works on a computed property with no backing field (it reads the getter), and on a `[Parameter]`.

### `[IgnoreState]`

On a field or property: leave it out. The tracker doesn't compare it, and doesn't count it as something it can't see.
Only use it for members that don't change what the component shows, like a cache or a cancellation token source. On any
other, a render that shows a change can be called avoidable.

On a component's `[Parameter]`, what the parent passes is still compared and listed as usual, values included: a new value
makes the render "necessary", and one that can't be compared makes it "can't tell". The mark only stops the tracker from
watching the parameter between renders, for a value the component sets itself or an object that's changed in place. So
only mark a parameter that doesn't change what the component shows. If it shows a list and something adds to that list,
the render that shows the new item can be called avoidable. For a parameter it shows, use immutable values, or mark a
collection `[TrackState(TrackCollectionContents = true)]` instead.

On a parameter with `CaptureUnmatchedValues`, the mark helps when the component's own changes to the attributes don't
matter. A render the parent asks for can still be "can't tell" if they differ from the last render's.

On an `[Inject]` property, it says the service doesn't change what the component shows, so it won't turn the
component's renders into "can't tell". An `@inject` directive can't take an attribute, so declare the service in
`@code` instead:

```razor
@using Blazor.WhyDidYouRender.Attributes

@code {
    [Inject, IgnoreState]
    private NavigationManager Navigation { get; set; } = default!;
}
```

That's for a component that only navigates. If it shows something from the service, like `Navigation.Uri`, leave
`[IgnoreState]` off, or a render that shows a new address can be called avoidable.

A component that gets its services through a primary constructor (.NET 9 and later) can mark the parameter:

```csharp
public partial class OrderList([IgnoreState] NavigationManager navigation) : TrackedComponentBase
```

If the class has another constructor with a parameter of the same name, mark it there too, or the mark doesn't count.
Without a primary constructor, mark the field you keep the service in. In such a class, the attribute on a constructor
parameter does nothing.

`Reason` is a note for whoever reads the code.

### `[IgnoreStateTracking]`

On a component class: don't compare its fields, like `EnableStateTracking` off does for every component. Its parameters
are still compared, and its renders still reported. `Reason` is a note for whoever reads the code.

### `[StateTrackingOptions]`

On a component class, to change the state-tracking settings for just that component: `EnableStateTracking`,
`AutoTrackFields`, `TrackInheritedFields` and `MaxFields` (`-1`, the default, uses `MaxTrackedFieldsPerComponent`).
`Description` is a note for whoever reads the code.

Heads up: when the attribute is there, its `AutoTrackFields` and `TrackInheritedFields` win over the app's settings, even
if you didn't set them. They're `true` then. `EnableStateTracking` only works one way: `false` stops comparing the
component's fields, but `true` can't bring that back when the app's `EnableStateTracking` is off, or its state-tracking
lists leave the component out.

```csharp
using Blazor.WhyDidYouRender.Attributes;
using Blazor.WhyDidYouRender.Components;

[StateTrackingOptions(MaxFields = 10, TrackInheritedFields = false)]
public partial class OrderGrid : TrackedComponentBase
```
