# How it works

WhyDidYouRender reports every render of a tracked component once: what asked for it, what changed, and a verdict.
This page walks through how it decides, and where it can't.

## One tracker per component

Every component that inherits `TrackedComponentBase` gets its own `ComponentRenderTracker`. The tracker wraps the
component's `BuildRenderTree`, so it sees every render that actually happens, no matter what caused it: an event, a
timer, an `await` in `OnInitializedAsync`, a parent passing parameters. It times the render right there too, so the
time you see is the component's own and not the tracker's.

Everything the tracker knows lives on the tracker, so it goes away when the component does. There's no global list
of components and nothing to clean up. Each user's renders go to that user's session - one per circuit, static SSR
request, WebAssembly app or MAUI WebView.

Tracking never throws into your code. If something goes sideways in the tracker, it logs it once for each component
type and kind of failure. It carries on when it can (one field or parameter it can't read or compare, an event handler's
name, a warning it couldn't send), and otherwise stops tracking that one component instance.

## What asked for the render

Between two renders, the tracker collects what asked for the next one:

- **Parameters set:** the parent rendered and passed parameters, and each one gets compared to what the component had.
- **An event:** a handler ran, named by its method: `event: IncrementCount`.
- **`StateHasChanged`:** counted, since Blazor folds several calls into one render: `3 StateHasChanged → 1 render`.
  Calls made through `InvokeAsync` say so: `StateHasChanged (via InvokeAsync)`. A call that `ShouldRender` says no to
  isn't counted. (A component that hosts its own tracker has to call `AfterStateHasChanged()` for that.)
- **Marked intentional:** the component called `StateHasChangedIntentionally()`.
- **Async lifecycle:** `OnInitializedAsync` or `OnParametersSetAsync` was running, waiting on an `await`, or had just
  finished. Blazor asks for renders of its own then, one of them right after the method finishes, and the tracker can't
  see whether it asked for this one. So a click or a parent's render in that time lists it too. (A component that hosts
  its own tracker never lists it.)

When none of those happened, the render came from somewhere the tracker can't see: Blazor itself, Hot Reload, or an
event in a component that hosts its own tracker.

## What it compares

**Parameters,** when the parent passes them, against what the component had:

- Simple values (numbers, strings, dates, enums, `Guid`s) by value. Values that .NET calls equal but that can
  print differently are a change, like `1.5m` and `1.50m`, `0.0` and `-0.0`, a `DateTime` of another `Kind`, a
  `DateTimeOffset` at the same moment with another offset, or a `Uri` written another way.
- Records and other types with value equality, by value. A new instance with the same values is "new instance, equal
  value", not a change, as long as its type can't change: every member is a simple value or another immutable type,
  set only when it's created. A record or class in there has to be `sealed` too, since a member declared as one that
  isn't can hold an object of a mutable class that derives from it. The tracker doesn't take the type's own `Equals` at
  its word, since a hand-written one may compare only an `Id`. It compares every field as well, private ones and nested
  objects included, and a difference in any of them is a change.
- A mutable object can't be compared when it's the same instance again, since the parent may have changed it in
  place, or when a new one is equal to the old. Equal says nothing about what it holds: a record or tuple holding a
  `List<T>` compares the list by reference, and an entity's `Equals` may compare only its `Id`. With
  `[TrackState(MaxComparisonDepth = 0)]`, a new instance of a class is a change instead, equal or not.
- A collection marked `[TrackState(TrackCollectionContents = true)]` by its items, against a copy from the last render
  instead of what the component has now, since either side can change a list in place. Items the component added and
  already showed aren't a change when the parent passes the list again. Ones that haven't been shown yet are. If the
  component replaces the list it's passed, by sorting it in `OnParametersSet` for example, it's still the parent's change
  when the items passed aren't the ones last shown.
- A `RenderFragment` is unchanged only when it's the exact same instance. A new one can't be compared, because it
  draws whatever its parent's state is now.
- Handlers and `EventCallback`s are unchanged when they call the same method on the same object. A new lambda can't
  be compared - it could capture anything.
- The same element (`ElementReference`) or `IJSObjectReference` passed again is unchanged. The same
  `IJSInProcessObjectReference` or `DotNetObjectReference<T>` can't be compared, since the component can read something
  else through it.
- An expression, like the `ValueExpression` that `@bind-Value` passes, can't be compared. Razor builds a new one on
  every parent render.
- Attributes captured with `CaptureUnmatchedValues` by their contents, each one by the rules above, against the ones the
  parent passed before. One that can't be compared makes the whole set "can't tell". So does the first set passed after
  a render that started over because tracking was off or the settings changed.

**Fields,** from one render to the next. That's every instance field and auto-property of the component and its base
classes, up to `TrackedComponentBase`, except parameters and injected services:

- Simple values and structs, tuples included, by value.
- Other objects by reference, so a new instance is a change.
- An `@ref`, an `IJSObjectReference` or a `DotNetObjectReference<T>` gets set once there's a first render to refer to.
  That isn't a change, but the component might show that it's there now (`disabled="@(_module is null)"`) or pass it on
  (`<Popover Anchor="_button" />`), so the next render is "can't tell". Replacing it later is a change, like with any
  other object, except for an `ElementReference`: Blazor sets a new one whenever it recreates the element, so that's
  "can't tell" again. `[TrackState]` makes every one of these a change.
- `[TrackState]` members by value, every field of an immutable type included, and
  `[TrackState(TrackCollectionContents = true)]` collections by their elements.
  [Configuration](configuration.md#attributes) has the details.
- `readonly` fields aren't compared, unless they're marked `[TrackState]`. One that holds an immutable value can't change
  at all. But one that holds a mutable object, like a `readonly List<T>`, can change on the inside without ever being
  reassigned, so it counts as something the tracker can't see into. For a collection,
  `[TrackState(TrackCollectionContents = true)]` helps, and `[TrackState]` alone doesn't.
- On Blazor's own base classes (`LayoutComponentBase`, `ErrorBoundaryBase` and `OwningComponentBase`), only properties
  your component can read count, like an error boundary's `CurrentException`. Their private fields are skipped, since
  your component can't show them, and so is `IsDisposed`, since a disposed component never renders.

When two classes a component is made of use the same name, the base class's is listed with its class in front, like
`CardBase._open`. A number after that, like `CardBase._open (2)`, means two base classes share both names, in different
namespaces for example.

**Parameters again, between renders.** A component can set its own parameter, like a text box does before it calls
`ValueChanged`. The tracker compares parameters from one render to the next too, so that shows up as a change, marked
"set by the component", even when the parent then passes the same value right back, or a new instance equal to it. If
what comes back can't be compared, like a mutable object, the verdict is "can't tell" instead.

**Handlers, `RenderFragment`s and expressions, between renders.** These are compared from one render to the next too. A
handler or `EventCallback` for the same method on the same object is unchanged, and so is the exact same instance of any
of them. A new `RenderFragment` for the same method on the same object can't be compared, so `ChildContent = BuildDefault`
in `OnParametersSet` makes the render "can't tell": it's a new delegate each time. With `ChildContent ??= BuildDefault`,
or a delegate kept in a field and assigned from there, it's unchanged as long as the parent leaves `ChildContent` out. Any
other one the component puts there is a change, "set by the component".

**Captured attributes, between renders.** The parent and the component can both change them, and the tracker can't see
who did. So it also copies them at each render, and when they're not surely the same as at the last one, and the parent
didn't pass a change, they're something it [can't see into](#what-makes-it-say-cant-tell). They're never "set by the
component".

**Injected services** aren't compared. The tracker can't see inside a service, so a component that has one never gets
told a render was avoidable, whether it asked for the render or its parent did. A few services don't count. See
[What makes it say "can't tell"](#what-makes-it-say-cant-tell).

## The verdict

The tracker goes down this list in order, and the first one that applies is the verdict:

1. **First render:** the component's first render, or its first since tracking was turned back on, the settings
   changed, or Hot Reload changed its code. It's the baseline the next render gets compared with.
2. **Necessary:** a parameter changed, or a field it compares changed. It names them.
3. **Necessary,** "asked for with StateHasChangedIntentionally": the component said this render is needed.
4. **Can't tell,** when `DetectAvoidableRenders` is off.
5. **Can't tell,** when no parameters, event or `StateHasChanged` asked for the render. The reason is the async lifecycle
   method if one is running or has just finished, and otherwise that nothing the tracker can see asked for it.
6. **Can't tell,** when the parent passed parameters but `TrackParameterChanges` is off.
7. **Can't tell,** when a parameter can't be compared. It names the parameters.
8. **Can't tell,** when the component has something the tracker can't see inside, whether the component or its parent
   asked for the render. A parent's render can be the one that shows a change in there. It names them.
9. **Can't tell,** when an async lifecycle method is running or has just finished, whatever else asked for the render.
   It may be one Blazor makes itself for that method, and then there's nothing to skip. (Not in a component that hosts
   its own tracker, which can't see those methods.)
10. **Avoidable:** nothing changed, and the tracker could see everything that could have. A child that its parent
    rendered again gets "the parent re-rendered and passed the same values". A render the component asked for gets
    "nothing it tracks changed since the last render", even if its parent asked for it too.

So a render only gets called avoidable when the tracker could see everything in the component that might have
changed what it shows. When it can't, it says "can't tell" and names what it couldn't see. It doesn't guess.

## What makes it say "can't tell"

"Mutable" here means anything the tracker can't be sure of. An object that never really changes still counts if its class
has a field, even a private one, that can be set later or can hold something mutable, like an array. So a `Task` is
mutable, and so is the plain `object` you `lock` on. A few of .NET's types are known not to change, whatever their fields:
`Type`, `Uri` and `Version`.

When nothing it compares changed, these make a render "can't tell", whether the component asked for it (an event or
`StateHasChanged`) or its parent did:

- A field or parameter that holds a mutable object, `readonly` or not, also inside a record or a tuple. A change in there
  doesn't make a new instance, so `[TrackState]` alone doesn't help. An error boundary's `CurrentException` is one, so a
  boundary never gets "avoidable".
- A field or parameter declared as an interface, an abstract class other than `Type`, or `object`, whatever it holds.
  `IJSObjectReference`, marked collections and some services have their own rules below.
- A field, parameter or service declared as a record or class that can't change, when the object in it is of one that
  derives from it and can. A plain `record Shape(string Name)` that isn't `sealed` is fine until it's a `MutableShape`.
- An object whose class the tracker can't look into, because one of its fields is of a type that can't be loaded (its
  assembly wasn't deployed, say). It could hold anything, so it counts as mutable wherever it is: in a field, a
  parameter, a service, a collection or another object. When the tracker finds that out, it logs what couldn't be loaded,
  unless it already logged a field or parameter it couldn't read or compare for that component type. It doesn't always
  look where something else makes it "can't tell" already, like a field declared as an interface.
- Something that holds a record or class that isn't `sealed`, even an immutable one: a record inside another record or
  a tuple, the items of an `ImmutableList<Shape>`, or a dictionary's keys or values, marked or not. The tracker doesn't
  look at every object in there, and any of them could be a `MutableShape`. The items of a list or set marked
  `[TrackState(TrackCollectionContents = true)]` don't have to be `sealed`, since it copies those and looks at each one.
- A field the component can read something else through: a component's `@ref` (`@_child.Count`), an
  `IJSInProcessObjectReference` (`@_module.Invoke<int>("getWidth")`), or a `DotNetObjectReference<T>`. That last one
  doesn't count when it refers to the component itself, `T` is the class that declares the field, and the field isn't
  `readonly`. An `ElementReference` or `IJSObjectReference` only counts right after it's set.
- Code in a field: an `EventCallback`, an expression, or a generic delegate with a mutable type in its angle brackets, like
  an `Action<List<string>>` or a `Func<Task>`. Other delegates don't count, a `RenderFragment` included, so a change in
  what they read [goes unseen](#what-it-cant-see-at-all). Code in a parameter has [rules of its own](#what-it-compares).
- A collection, unless it's marked `[TrackState(TrackCollectionContents = true)]`. One from `System.Collections.Immutable`
  with immutable items, like an `ImmutableList<string>`, doesn't need the mark. A marked one still counts when:
  - its items are mutable objects, since the copy holds the same objects, or could be anything, like an `ArrayList`'s;
  - it's declared as an `IEnumerable<T>` or `IQueryable<T>`, even if it holds a list, or it's a lazy sequence, which is
    never enumerated. Declare it as a collection, like `IReadOnlyList<T>`;
  - it has more than 1,000 items and looks unchanged. Only the first 1,000 get copied, so a change past them would go
    unseen;
  - it can hold more than its items, like a `PagedList<T>` with a `TotalCount`. Only the items get copied, so a new total
    would go unseen. The collections in `System.Collections` and the namespaces under it don't count, except
    `BlockingCollection<T>`, which also has `IsAddingCompleted`. Neither does a class that only adds methods to one of
    them, unless it wraps one that holds more, like a class derived from `Collection<T>` around a `PagedList<T>`. Any other
    class with fields does, .NET's `BindingList<T>` and `ArraySegment<T>` and ASP.NET Core's `StringValues` included. It
    goes by the object itself, so a field declared `List<T>` that holds a `PagedList<T>` counts too.
- A member it couldn't read: a `[TrackState]` property that threw, or a collection another thread changed while it was
  being copied. That render is "can't tell", and so is the next one, which has nothing to compare that member with.
- A field or parameter it couldn't compare, because an `Equals` threw. Only that render is "can't tell": the next one
  still has a value to compare with.
- Attributes captured with `CaptureUnmatchedValues` that aren't surely the same as at the last render, when the parent
  didn't pass a change. They are when they have the same names in the same order, each with an unchanged value. They
  aren't when, now or at the last render:
  - there were none (`null`) and there's a set now, even an empty one, or the other way around;
  - one of them can't be compared, like a new lambda, a mutable object or an expression;
  - they're a lazy sequence, like what `Where` or `Append` returns, which is never enumerated. End it with
    `ToDictionary` or `ToList`;
  - they're an object that can hold more than its pairs, like a dictionary class with a property of its own;
  - they couldn't be read or copied.

  `[IgnoreState]` on the property leaves this out for renders the component asks for, but not for the parent's.
- A field the settings or `[StateTrackingOptions]` leave out: past `MaxTrackedFieldsPerComponent` or `MaxFields`, inherited
  with `TrackInheritedFields` off, or not marked `[TrackState]` with `AutoTrackFields` off.
- Every field, marked `[TrackState]` or not, when state tracking is off for the component. `EnableStateTracking` does
  that, in the settings or in `[StateTrackingOptions]`, and so do `[IgnoreStateTracking]`, `IncludeInStateTracking` and
  `ExcludeFromStateTracking`. A `readonly` field that holds something immutable doesn't count then, and
  neither does one marked `[IgnoreState]`.
- Any parameter but a handler, a `RenderFragment` or an expression (the `ValueExpression` a bound input gets), when
  `TrackParameterChanges` is off. Captured attributes count then when there are any, or were at the last render, whatever
  they hold. A handler, `RenderFragment` or expression parameter only counts when it isn't the one from the last render,
  whether the component or its parent replaced it. Parameters marked `[IgnoreState]` don't count.
- An injected service, whether it comes through `[Inject]`, `@inject` or a constructor. One declared as a class that
  can't change doesn't count. Neither do services that never hold what a component shows: `ILogger`, `ILoggerFactory`,
  `IJSRuntime`, `HttpClient`, `IHttpClientFactory`, the string localizers and WhyDidYouRender's own `IRenderTrackingSession`.
  `IConfiguration` does count, since its values can change when it reloads. So does `IJSInProcessRuntime`, since the
  component can show what its `Invoke` returns, and `IServiceProvider`, since it can show any service it gets from one:
  `@Services.GetRequiredService<Cart>().Count`.
- Any other mutable object a class uses from its primary constructor. It counts as a service, so replacing it with a new
  one is "can't tell" too, not "necessary".
- The service an `OwningComponentBase<TService>` owns, by the same rules, except that its class has to be `sealed` not to
  count. Looking at the service would create it, and you can't put an attribute on it. So if it
  doesn't change what the component shows, inherit `OwningComponentBase` and keep the service in a field of your own
  marked `[IgnoreState]`.

Renders the parent asks for are also "can't tell" when a parameter or captured attribute can't be compared: a mutable
object, whether the same instance or a new equal one, a new `RenderFragment` (like the page a layout gets as its
`Body`), a new lambda, an expression, or a parameter with no property, which the component reads itself in
`SetParametersAsync`. One whose `Equals` or getter throws, or a collection that changes while it's being copied, can't
be compared either. `[IgnoreState]` on the parameter doesn't help here: what the parent passes is still compared.

To get a real verdict instead:

- Use immutable records for what you show, and replace them instead of changing them. Make them `sealed`, so the
  tracker knows nothing mutable derives from them: `public sealed record Address(string Street, string City);`. A record
  inside another record, a tuple, an immutable collection or a dictionary has to be.
- Mark collections `[TrackState(TrackCollectionContents = true)]`, and keep their items immutable. Use a
  plain collection there, like `List<T>`, `HashSet<T>` or `Dictionary<TKey, TValue>`, and keep anything else, like a
  page's total count, in a field or parameter of its own.
- If you write a parameter's `get` and `set` yourself, mark the field behind it `[TrackState]`. The tracker can't be
  sure that field belongs to the parameter, so without it a new but equal object from the parent shows up as a change to
  the field. When the parent passes a change, a field named after the parameter, like `_text` for `Text`, usually isn't
  listed too if it went from the same value to the same value. Don't use `[IgnoreState]` there: it hides the component's
  own changes to what the field holds.
- Mark anything that doesn't change what the component shows with `[IgnoreState]`: a cache, a cancellation token
  source, a service that only does work (one that saves an order, say). [Configuration](configuration.md#ignorestate)
  shows where the mark goes for a service.

## What it can't see at all

The tracker compares the component's own fields, parameters and services. If a component shows something from
outside those, it can show something new while none of them changed, and WhyDidYouRender would call that render
avoidable when it wasn't. That covers:

- static fields and properties, the component's own or another class's;
- the clock, `Random` and anything else read fresh in `BuildRenderTree`;
- JavaScript called through a cast while rendering: an injected `IJSRuntime` cast to `IJSInProcessRuntime`, or a field
  or parameter declared `IJSObjectReference` cast to `IJSInProcessObjectReference`. Keep it in a field declared as the
  in-process type and it counts;
- objects reached some other way than through a field, a parameter or an injected service, like a service taken
  straight from `OwningComponentBase`'s `ScopedServices` while rendering. Keep it in a field and it counts. One taken
  from an `IServiceProvider` you inject is "can't tell", since the provider counts;
- what code in a parameter or field reads when the component runs it: a `Func<T>` it calls, a `RenderFragment` it draws,
  or an expression parameter it compiles. The tracker sees when the code is replaced, by the parent or by the component
  itself, but not what the same code gives back this time.

Components that don't inherit `TrackedComponentBase`, and don't host a `ComponentRenderTracker`, aren't tracked at
all. Neither is an app published with Native AOT. [Trimmed apps and Native AOT](#trimmed-apps-and-native-aot) has more.

A tracker that a component hosts itself can't see the component's events. A render that only an event asked for is
"can't tell" when nothing the tracker compares changed. Sometimes handling the event makes the parent render the
component too. Blazor does both in one render then, and it's judged like any other render the parent asks for.

It also can't see that `OnInitializedAsync` or `OnParametersSetAsync` is running or has just finished. A render the
parent asks for in that time is judged like any other, so it can be "avoidable". One that only Blazor asked for is
"can't tell" when nothing the tracker compares changed.

## Trimmed apps and Native AOT

A trimmed publish removes the code that nothing uses, and WebAssembly apps get one by default. Tracking works there, with
`TrimMode` `partial` (the default for WebAssembly) and with `full`. WhyDidYouRender is trimmed too, and adds no trim
warnings to your publish.

A field the trimmer removed isn't compared. No code used it, so nothing your components show depends on it. An object
that could only have changed through that field can't change without it, so a render can be "avoidable" where it would
be "can't tell" in the untrimmed app.

**One kind of property needs your help.** You can skip this if you publish with the default settings, and your tracked
components and the base classes they inherit are all in the app itself, its `.Client` project included.

It's a `[TrackState]` property that no code reads, like `Version` in this base class from a library:

```csharp
public abstract class CartPage : TrackedComponentBase
{
    [TrackState]
    private int Version => CartStore.Version;
}
```

Only the tracker reads it, and the trimmer can't see that. So it can remove the property from a trimmed assembly: a
library marked `IsTrimmable`, or with `TrimMode` `full` anything the app doesn't keep. Blazor only has it keep the
property if the app that's trimmed creates the component in a way the trimmer can follow, like with a tag
(`<CartBadge />`). It can't follow the router to a page, or a type in `DynamicComponent` or `DefaultLayout`. And in a Blazor
Web App, it trims the client without seeing the server project's markup.

If the tracker can't see what the property stands for in any other way, like static state or a field marked
`[IgnoreState]`, a render that shows a change there is called avoidable, and it wasn't. Any one of these fixes it:

- Use the property in what the component shows: `@Version` instead of `@CartStore.Version`.
- Put `[DynamicDependency(nameof(Version))]` on the constructor of the class that has the property.
- Keep the whole assembly: `<TrimmerRootAssembly Include="YourLibrary" />` in an `ItemGroup` of the app's project file, or
  the `.Client` project's in a Blazor Web App.

**WebAssembly compiled with AOT works.** That's `RunAOTCompilation`, which isn't the same as Native AOT. Tracking stays on,
and an app gets the same verdicts with it as without. That's tested on .NET 8, 9 and 10 with the default `TrimMode`, and on
.NET 10 also with `full` and in a Blazor Web App's client.

**Native AOT isn't supported.** That's `PublishAot`. An app published with it normally hides its components' fields from
the tracker. Then it stays off, for every component, and logs one warning (event id 1107). The same app under `dotnet run`
is tracked.

## Where renders show up

[What it prints](output.md) shows each output word for word, says
[which renders don't reach the browser](output.md#what-doesnt-reach-the-browser), and has
[where to look](output.md#when-nothing-shows-up) on each hosting model. In WebAssembly, `ILogger` already writes to the
browser console, so with `Output` at `Both` no render shows there twice.

A component that calls `StateHasChanged` from another thread, like a timer's, gets [one warning](output.md#log-lines),
which says what to do instead. Single-threaded WebAssembly only has the one thread, so it never warns there.

## What it costs

At each render, the tracker reads each field and parameter it compares, checks them against the last render's, and
only formats the report when an output is listening. `[TrackState(TrackCollectionContents = true)]` copies the
collection at every render, so save it for collections that are small or that matter. Browser console output is
formatted on the render thread and sent in batches, one call per batch, without holding up the render.

The tracker works out which fields and parameters a component type has by reflection, once, when one is first tracked.
It doesn't where nothing is registered, tracking is off, or the settings leave the component out. Comparing a value
still looks at that value's type, so if a tracked component is passed one that isn't, its type is looked at like any
other value's.

It's a development tool. [Getting started](getting-started.md#only-in-development) shows how to register it only in
development.

On .NET 10, ASP.NET Core has its own Blazor metrics, like `aspnetcore.components.render_diff.duration` and
`aspnetcore.components.handle_event.duration`. WhyDidYouRender doesn't repeat those. Its metrics are per component,
tagged with the verdict and what asked for the render.
