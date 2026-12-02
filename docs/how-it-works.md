# How it works

WhyDidYouRender reports every render of a tracked component once: what asked for it, what changed, and a verdict.
This page is how it decides, and where it can't.

## One tracker per component

A component that inherits `TrackedComponentBase` gets its own `ComponentRenderTracker`. The tracker wraps the
component's `BuildRenderTree`, so it sees every render that actually happens, whatever caused it: an event, a
timer, an `await` in `OnInitializedAsync`, a parent passing parameters. It times the render there too, so the time
is the component's own, not the tracker's.

Everything the tracker knows lives on the tracker, so it goes when the component does. There's no global list of
components and nothing to clean up. Each user's renders go to that user's session: one per circuit, static SSR
request, WebAssembly app or MAUI WebView.

Tracking never throws into your code. If something goes wrong in the tracker, it logs it once for that component
type and stops tracking that one component.

## What asked for the render

Between two renders, the tracker collects what asked for the next one:

- **Parameters set:** the parent rendered and passed parameters, with each one compared to what the component had.
- **An event:** a handler ran, named by its method: `event: IncrementCount`.
- **`StateHasChanged`:** counted, because Blazor renders several calls once: `3 StateHasChanged → 1 render`. Calls
  made through `InvokeAsync` say so: `StateHasChanged (via InvokeAsync)`.
- **Marked intentional:** the component called `StateHasChangedIntentionally()`.
- **Async lifecycle:** the render happened while `OnInitializedAsync` or `OnParametersSetAsync` was still running,
  around an `await`.

When none of these happened, the render came from somewhere the tracker can't see: Blazor itself, Hot Reload, or
an event in a component that hosts its own tracker.

## What it compares

**Parameters,** when the parent passes them, with what the component had:

- Simple values (numbers, strings, dates, enums, `Guid`s) by value.
- Records and other types with value equality by value. A new instance with the same values is "new instance, equal
  value", not a change.
- The same instance of a mutable object again can't be compared: the parent may have changed it in place.
- A `RenderFragment` is unchanged only when it's the very same instance. A new one can't be compared, because it
  draws whatever its parent's state is now.
- Handlers and `EventCallback`s are unchanged when they call the same method on the same object. A new lambda can't
  be compared: it could capture anything.
- Attributes captured with `CaptureUnmatchedValues` by their contents.

**Fields,** between one render and the next. That's every instance field and auto-property of the component and its
base classes, up to `TrackedComponentBase`, except parameters and injected services:

- Simple values by value.
- Everything else by reference: a new instance is a change.
- `[TrackState]` members by value, and `[TrackState(TrackCollectionContents = true)]` collections by their
  elements. [Configuration](configuration.md#attributes) has the details.
- `readonly` fields aren't compared. One that holds an immutable value can't change at all. One that holds a mutable
  object, such as a `readonly List<T>`, can change inside without being reassigned, so it counts as something the
  tracker can't see into.

**Parameters again, between renders.** A component can set its own parameter, as a text box does before it calls
`ValueChanged`. The tracker compares parameters from one render to the next too, so that shows as a change, marked
"set by the component", even when the parent then passes the same value back.

**Injected services** aren't compared. The tracker can't see inside a service, so a component that has one is never
told that its own renders were avoidable. See [What makes it say "can't tell"](#what-makes-it-say-cant-tell).

## The verdict

The tracker goes through these in order, and the first that applies is the verdict:

1. **First render:** the component's first render, or its first since tracking was turned back on, the settings
   changed, or Hot Reload changed its code. It's the baseline the next render is compared with.
2. **Necessary:** a parameter changed, or a field it compares changed. It names them.
3. **Necessary,** "asked for with StateHasChangedIntentionally": the component said this render is needed.
4. **Can't tell,** when `DetectUnnecessaryRerenders` is off.
5. **Can't tell,** when nothing the tracker can see asked for the render.
6. **Can't tell,** when the parent passed parameters but `TrackParameterChanges` is off.
7. **Can't tell,** when a parameter can't be compared. It names the parameters.
8. **Can't tell,** when the component asked for the render itself (an event or `StateHasChanged`) and has something
   the tracker can't see inside. It names them.
9. **Can't tell,** when the render continues an async lifecycle method. Blazor makes that render itself, so there's
   nothing to skip.
10. **Avoidable:** nothing changed, and the tracker could see everything that could have. A child that its parent
    rendered again gets "the parent re-rendered and passed the same values". A render the component asked for gets
    "nothing it tracks changed since the last render".

So a render is only called avoidable when the tracker could see everything in the component that might have
changed what it shows. When it can't, it says "can't tell" and names what it couldn't see, instead of guessing.

## What makes it say "can't tell"

These make the component's own renders (events and `StateHasChanged`) "can't tell":

- A field that holds a mutable object, compared by reference. A change inside it doesn't make a new instance.
- A collection, unless it's marked `[TrackState(TrackCollectionContents = true)]`.
- A collection marked that way whose items are mutable objects, since the copy holds the same objects. And one
  longer than the 1,000 elements it copies, for a render where it looks unchanged.
- A `readonly` field that holds a mutable object.
- A field the settings leave out: past `MaxTrackedFieldsPerComponent`, inherited with `TrackInheritedFields` off,
  or not marked `[TrackState]` with `AutoTrackSimpleTypes` off.
- A parameter that holds a mutable object, which the component could change in place.
- Any parameter but a handler or a `RenderFragment`, when `TrackParameterChanges` is off.
- An injected service, whether through `[Inject]`, `@inject` or a constructor. Services that never hold what a
  component shows don't count: `ILogger`, `ILoggerFactory`, `IJSRuntime`, `IServiceProvider`, `IConfiguration`,
  `HttpClient`, `IHttpClientFactory` and the string localizers.

Renders the parent asks for are "can't tell" when a parameter can't be compared: the same mutable object, a new
`RenderFragment`, or a new lambda.

To get a verdict instead:

- Use immutable records for what you show, and replace them instead of changing them.
- Mark collections `[TrackState(TrackCollectionContents = true)]`, and keep their items immutable.
- Mark what doesn't change what the component shows with `[IgnoreState]`: a cache, a cancellation token source, a
  service that only does work, such as one that saves an order. An `@inject` directive can't take an attribute, so
  declare the service in `@code` as `[Inject, IgnoreState]`.

## What it can't see at all

The tracker compares the component's own fields, parameters and services. A component that shows something from
outside them can show something new while none of them changed, and WhyDidYouRender would call that render
avoidable when it wasn't. That covers:

- static fields and properties, the component's own or another class's;
- the clock, `Random` and anything else read fresh in `BuildRenderTree`;
- objects reached some other way than through a field, a parameter or an injected service.

Components that don't inherit `TrackedComponentBase`, and don't host a `ComponentRenderTracker`, aren't tracked at
all. A component that hosts its own tracker can't see its events, so a render after one is "can't tell", never
avoidable.

## Where renders show up

Static SSR and prerendered renders happen on the server before there's a browser connection. They're logged there,
and the browser console starts with the first interactive render. In WebAssembly, `ILogger` already writes to the
browser console, so with `Output` at `Both` each render shows there once.

A component that calls `StateHasChanged` from another thread, such as a timer's, gets one warning. Blazor throws
there, or quietly ignores the call when a render is already queued. The warning says to use
`await InvokeAsync(StateHasChanged)`. In single-threaded WebAssembly there's only one thread, so it never warns.

[What it prints](output.md) shows each output word for word.

## What it costs

At each render, the tracker reads each field and parameter it compares, compares them with the last render's, and
formats the report only when an output is listening. `[TrackState(TrackCollectionContents = true)]` copies the
collection at every render, so keep it to collections that are small or matter. Browser console output is formatted
on the render thread and sent in batches, one call per batch, without holding up the render.

It's a development tool. [Getting started](getting-started.md#only-in-development) shows how to register it only in
development.

On .NET 10, ASP.NET Core has its own Blazor metrics, such as `aspnetcore.components.render_diff.duration` and
`aspnetcore.components.handle_event.duration`. WhyDidYouRender doesn't repeat them. Its metrics are per component,
tagged with the verdict and what asked for the render.
