# What WhyDidYouRender prints

Times and session ids in the examples change from run to run.

Every render of a tracked component gets reported once, with a verdict, the reason for it, and what asked for the
render. It can go to up to three outputs, which you pick with the `Output` setting:

- **`Console`:** one log line per render through `ILogger`.
- **`BrowserConsole`:** one collapsed group per render in the user's own browser console.
- **`OpenTelemetry`:** metrics, plus spans if you ask for them.

Don't see anything? Go to [When nothing shows up](#when-nothing-shows-up).

## Verdicts

| Verdict | Meaning |
| --- | --- |
| `first render` | The component's first render, or its first since tracking started over: the baseline later renders are compared with. |
| `necessary` | A parameter or a field it compares changed. Or the component asked for the render with `StateHasChangedIntentionally()`, which says so instead. |
| `avoidable` | Nothing it compares changed, and it could see everything in the component that could have. |
| `can't tell` | Nothing it compares changed, but it can't be sure the render was avoidable. Usually it can't see inside something, like a mutable object, an injected service or a `RenderFragment`. |

[How it works](how-it-works.md#the-verdict) has the rules.

## Log lines

Renders log under the `Blazor.WhyDidYouRender.Renders` category, one line each:

```text
{Component} render #{N}: {verdict} — {why} [{what asked for it}] ({time}) [session {id}]
```

Avoidable and frequent renders log as warnings, and the rest as information. The library's own problems log under
`Blazor.WhyDidYouRender`, so you can set the two levels separately. Every entry has a fixed event id:

| Event id | Level | Category | What |
| --- | --- | --- | --- |
| 1000 | Debug | `Blazor.WhyDidYouRender` | A session started. |
| 1100 | Warning | `Blazor.WhyDidYouRender` | Something failed while tracking a component. The message says whether that instance is still tracked. Logged once per component type and kind of failure. |
| 1101 | Warning | `Blazor.WhyDidYouRender` | An output failed, and is off for that session. |
| 1102 | Warning | `Blazor.WhyDidYouRender` | The browser console script couldn't load, so that output is off for that session. See [below](#when-the-browser-console-script-cant-load). |
| 1103 | Warning | `Blazor.WhyDidYouRender` | The browser console output failed, and is off for that session. |
| 1104 | Debug | `Blazor.WhyDidYouRender` | The browser couldn't be reached, so browser output paused. |
| 1105 | Debug | `Blazor.WhyDidYouRender` | A session has no browser console output, and why. |
| 1106 | Information | `Blazor.WhyDidYouRender` | A server outside Development is keeping the browser console off. Logged once. |
| 1107 | Warning | `Blazor.WhyDidYouRender` | The app is compiled with Native AOT, where the library can't see components' fields, so tracking is off whatever the settings say. Logged once. |
| 1200 | Error | `Blazor.WhyDidYouRender` | The settings are invalid or can't be read, so tracking is off. |
| 1201 | Warning | `Blazor.WhyDidYouRender` | Reloaded settings are invalid or can't be read, so the previous ones stay. |
| 1202 | Warning | `Blazor.WhyDidYouRender` | A setting is probably not what you meant, is a 3.x setting, or is invalid while `Enabled` is `false`. |
| 2000 | Information or Warning | `Blazor.WhyDidYouRender.Renders` | A render. |
| 2100 | Warning | `Blazor.WhyDidYouRender.Renders` | `StateHasChanged` was called from a background thread. |

```text
Counter render #1: first render — the baseline later renders are compared with [parameters set] (0.8 ms) [session 1a2b3c4d]
Counter render #2: necessary — _currentCount changed [event: IncrementCount] (0.1 ms) [session 1a2b3c4d]
AvoidableChild render #2: avoidable — the parent re-rendered and passed the same values [parameters set (1)] (0.1 ms) [session 1a2b3c4d]
Batched render #2: necessary — _clicks changed [event: ClickThreeTimesOver, 3 StateHasChanged → 1 render] (0.1 ms) [session 1a2b3c4d]
```

What asked for the render reads the same in the log and the browser console.
[How it works](how-it-works.md#what-asked-for-the-render) explains the kinds. Some say more:

- **`parameters set (1)`:** how many parameters the component was passed, changed or not. Cascading ones count, and a
  `CaptureUnmatchedValues` parameter always counts as one, however many attributes it captures. There's no number when
  there's nothing to count, or when `TrackParameterChanges` is off.
- **`event: SaveAsync (after await)`:** Blazor renders twice for a handler that has to wait for something, once when it
  starts waiting and once when it's done. This is the second one. The first is just `event: SaveAsync`.
- **`event: lambda in OnInitialized`:** the handler is a lambda, which has no name, so it's named after the method it's
  written in. One written in the markup is `event: inline lambda`.

A component that calls `StateHasChanged` from a background thread gets one warning, the first time it happens (event
id 2100):

```text
Ticker called StateHasChanged from a background thread. Blazor only renders a component from its renderer's thread. Use await InvokeAsync(StateHasChanged) instead: called directly from another thread, StateHasChanged throws, or does nothing at all when a render is already queued. [session 1a2b3c4d]
```

`Verbosity` changes how much each line says:

- **`Minimal`:** `Counter render #2: necessary [session 1a2b3c4d]`.
- **`Normal`** (the default): like the lines above.
- **`Verbose`:** the changes come after the time: `Counter render #2: necessary — _currentCount changed [event: IncrementCount] (0.1 ms); _currentCount: 0 → 1 [session 1a2b3c4d]`.

In a value, line breaks, other control characters and characters that change the text direction print as C#-style
escapes (`\n`, `\u001b`), a backslash as `\\`, and a quote inside a quoted string as `\"`. So text a visitor typed can't
start a log line of its own, or end its own quotes. The browser console shows values the same way.

## Browser console

Each render is one collapsed group, in the browser console of the user whose render it was. Other users' renders never
show up there. A server outside the Development environment keeps it off [by default](configuration.md#privacy). The
title has the verdict, colored by verdict, and how long it took. Inside, in this order:

1. why it got that verdict;
2. what asked for the render;
3. a table of what changed;
4. a tip, when there's one worth giving;
5. the session id and, on .NET 9 and later, the renderer that drew it, like `Server` or `WebAssembly`.

The table lists real changes first, then parameters it can't compare, new instances with an equal value, and unchanged
parameters. `Verbose` log lines use the same order, so a long list is cut from the least useful end.

It stops at `MaxChangesListed` rows, 10 unless you change it, and a line under it counts the rest: `…and 2 more`. With
`MaxChangesListed` at 0 there's no table, only the count: `3 parameters or fields not listed`. Not all of those changed,
since unchanged parameters have a row too. A `Verbose` log line has ` and 2 more` after the last change it lists, or
`3 parameters or fields not listed` in place of the changes.

Avoidable and frequent renders are warnings: the first line inside their group is a `console.warn`. A group has no level
of its own, but browsers with Chromium's dev tools show it when something inside it matches the level filter. So set the
console to show only warnings to hide every other render. Other warnings, your app's included, still show.

Clicking a counter, in Interactive Server:

```text
▶ [WhyDidYouRender] Counter render #2 necessary (0.1 ms)
    _currentCount changed
    Asked for by: event: IncrementCount
    ┌─────────┬───────┬───────────────┬────────┬───────┬──────┐
    │ (index) │ kind  │ name          │ before │ after │ note │
    ├─────────┼───────┼───────────────┼────────┼───────┼──────┤
    │ 0       │ state │ _currentCount │ 0      │ 1     │      │
    └─────────┴───────┴───────────────┴────────┴───────┴──────┘
    session 1a2b3c4d · Server
```

A child whose parent rendered it again with the same object parameter:

```text
▶ [WhyDidYouRender] AvoidableChild render #2 avoidable (0.1 ms)
    the parent re-rendered and passed the same values
    Asked for by: parameters set (1)
    ┌─────────┬───────────┬──────────┬─────────────────┬─────────────────┬───────────┐
    │ (index) │ kind      │ name     │ before          │ after           │ note      │
    ├─────────┼───────────┼──────────┼─────────────────┼─────────────────┼───────────┤
    │ 0       │ parameter │ Settings │ (ChildSettings) │ (ChildSettings) │ unchanged │
    └─────────┴───────────┴──────────┴─────────────────┴─────────────────┴───────────┘
    Tip: When a parent renders, Blazor re-renders a child unless it can tell that no parameter changed, and it only can for strings, numbers and a few other types. If this render is expensive, override ShouldRender.
    session 1a2b3c4d · Server
```

The same kind of report in Chrome, from the sample page where a parent passes one settings object every time:

![Chrome's console with BoardSettingsView render #5 open. It's avoidable: the parent re-rendered and passed the same values. The table lists the Settings parameter as unchanged, with the tip about ShouldRender below it.](images/avoidable-child.png)

A render that's one of many in a second says so after the time:

```text
▶ [WhyDidYouRender] SearchBox render #8 necessary (0.1 ms, frequent: 7 renders in the last second)
    _text changed
    ...
```

Three `StateHasChanged` calls in one click handler, which Blazor renders just once:

```text
▶ [WhyDidYouRender] Batched render #2 necessary (0.1 ms)
    _clicks changed
    Asked for by: event: ClickThreeTimesOver, 3 StateHasChanged → 1 render
    ...
```

A timer that calls `InvokeAsync(StateHasChanged)` after changing a field:

```text
▶ [WhyDidYouRender] Ticker render #5 necessary (0.1 ms)
    _ticks changed
    Asked for by: StateHasChanged (via InvokeAsync)
    ...
```

A click in a component with an injected service it can't see inside:

```text
▶ [WhyDidYouRender] CartBadge render #2 can't tell (0.1 ms)
    it can't see inside Cart
    Asked for by: event: AddToCart
    Tip: If a service doesn't change what this component shows, mark it [IgnoreState], on its [Inject] property (an @inject line can't take it) or its primary constructor parameter.
    session 1a2b3c4d · Server
```

An input with a `ValueExpression` parameter, when the parent that uses `@bind-Value` on it renders again:

```text
▶ [WhyDidYouRender] BoundInput render #2 can't tell (0.1 ms)
    ValueExpression can't be compared
    Asked for by: parameters set (3)
    ...
    Tip: An expression, like the ValueExpression that @bind-Value passes, can't be compared. If this component doesn't use it, remove the parameter: @bind-Value only passes one to a component that has it.
    session 1a2b3c4d · Server
```

A text box that set its own `Value` before calling `ValueChanged`, so the parent passed the same value back:

```text
▶ [WhyDidYouRender] TextBox render #2 necessary (0.1 ms)
    Value changed
    Asked for by: parameters set (2), event: OnInput
    ┌─────────┬───────────┬──────────────┬─────────────────────────┬─────────────────────────┬──────────────────────┐
    │ (index) │ kind      │ name         │ before                  │ after                   │ note                 │
    ├─────────┼───────────┼──────────────┼─────────────────────────┼─────────────────────────┼──────────────────────┤
    │ 0       │ parameter │ Value        │ "a"                     │ "ab"                    │ set by the component │
    │ 1       │ parameter │ ValueChanged │ (EventCallback<String>) │ (EventCallback<String>) │ unchanged            │
    └─────────┴───────────┴──────────────┴─────────────────────────┴─────────────────────────┴──────────────────────┘
    session 1a2b3c4d · Server
```

A click whose handler calls `StateHasChangedIntentionally()`:

```text
▶ [WhyDidYouRender] TaskBoard render #3 necessary (0.1 ms)
    asked for with StateHasChangedIntentionally, so it isn't judged
    Asked for by: event: RefreshBoard, StateHasChanged, marked intentional
    session 1a2b3c4d · Server
```

The background-thread warning is its own `console.warn`, not a group:

```text
⚠ [WhyDidYouRender] Ticker called StateHasChanged from a background thread
  Blazor only renders a component from its renderer's thread. Use await InvokeAsync(StateHasChanged) instead: called directly from another thread, StateHasChanged throws, or does nothing at all when a render is already queued.
  session 1a2b3c4d · Server
```

The same warning in Chrome, from the sample page for it:

![Chrome's console with the warning that BackgroundThread called StateHasChanged from a background thread, highlighted between collapsed render reports.](images/background-thread-warning.png)

At `Minimal` verbosity, each render is one line instead of a group, and the line itself is the warning when the render is
avoidable or frequent:

```text
[WhyDidYouRender] Counter render #2 necessary (0.1 ms)
```

### What doesn't reach the browser

- **Prerendered and static renders.** They happen on the server before there's a browser connection, so they only
  show up in the server log. The browser's first group is the first interactive render.
- **Renders while the browser can't be reached.** Output pauses, and once the browser is back it tells you how many
  it missed, warnings included:

  ```text
  [WhyDidYouRender] 12 message(s) weren't shown: the browser couldn't be reached, or too many arrived at once.
  ```

- **One the browser couldn't draw.** The rest still show, and a note in its place has the error:

  ```text
  [WhyDidYouRender] A render or warning couldn't be shown in full: TypeError: ...
  ```

Pausing and resuming an Interactive Server circuit starts a new session, with a new id. If the circuit pauses right after
a render, the browser console can also show this uncaught error:

```text
Error: Cannot send data if the connection is not in the 'Connected' State.
```

It comes from Blazor, and any JavaScript call from .NET that's still running at the pause can cause it. It does this
output no harm, but if it gets in your way, take `BrowserConsole` out of `Output`.

### When the browser console script can't load

The browser console output needs a script from the package. If it can't load (static files aren't served, the base path
is wrong, or a content security policy blocks it), that output turns off for the session and logs a warning with event
id 1102. The other outputs carry on.

In WebAssembly, `Both` normally leaves `ILogger` out, because it writes to the browser console too. Once the browser
console output has turned itself off, for this or any other reason, renders and warnings go to `ILogger` instead, as
[log lines](#log-lines). The ones from before it turned off, usually each component's first render, aren't shown
anywhere. With `BrowserConsole` alone, renders never go to `ILogger`.

## OpenTelemetry

Nothing is recorded unless `Output` includes `OpenTelemetry`. `AddWhyDidYouRenderTelemetry` turns it on for you.
In WebAssembly, metrics also need `<MetricsSupport>true</MetricsSupport>` in the project file, and the Aspire package's
[README](../src/Blazor.WhyDidYouRender.Aspire/README.md#set-it-up) says when and why.

Every name is a constant on `WhyDidYouRenderTelemetry`.

- **Meter `Blazor.WhyDidYouRender`:**
  - `blazor.whydidyourender.renders` counts renders, tagged with `whydidyourender.component`,
    `whydidyourender.trigger` and `whydidyourender.verdict`.
  - `blazor.whydidyourender.render.duration` records render time in seconds, with the same three tags.
    Its histogram buckets run from 0.0001 (0.1 ms) to 1 second, with one ending at 0.0167, a frame at 60 fps. They
    need OpenTelemetry 1.10 or later. On an older version, set them where the app sets up its metrics, and remove this
    when you move to 1.10 or later, because a view overrides the library's own buckets:

    ```csharp
    metrics.AddView(
        "blazor.whydidyourender.render.duration",
        new ExplicitBucketHistogramConfiguration
        {
            Boundaries = [0.0001, 0.00025, 0.0005, 0.001, 0.0025, 0.005, 0.01, 0.0167, 0.025, 0.05, 0.1, 0.25, 0.5, 1],
        });
    ```

  - `blazor.whydidyourender.warnings` counts warnings, tagged with `whydidyourender.component` and
    `whydidyourender.warning`.
- **ActivitySource `Blazor.WhyDidYouRender`:** a `WhyDidYouRender.Render` span per render, but only when
  `OpenTelemetrySpans` asks for them (`Avoidable` or `All`). Each span is its own trace, linked to whatever was
  running when the render happened. It carries `whydidyourender.component`, `whydidyourender.trigger`,
  `whydidyourender.verdict`, `whydidyourender.render_number` and `whydidyourender.session`.

| Tag | Constant | On | Value |
| --- | --- | --- | --- |
| `whydidyourender.component` | `ComponentTag` | metrics, spans | The component's type name, with generic arguments. It names the same component as `aspnetcore.components.type` in ASP.NET Core's own Blazor telemetry (meter and activity source `Microsoft.AspNetCore.Components`, .NET 10 and later), but ours is the type name with generic arguments. |
| `whydidyourender.trigger` | `TriggerTag` | renders, render time, spans | `first`, `intentional`, `event`, `state_has_changed`, `parameters`, `lifecycle` or `none`. |
| `whydidyourender.verdict` | `VerdictTag` | renders, render time, spans | `first_render`, `necessary`, `avoidable` or `undetermined`. |
| `whydidyourender.warning` | `WarningTag` | warnings | `state_has_changed_off_renderer_thread`. |
| `whydidyourender.render_number` | `RenderNumberTag` | spans | The component instance's render number, from 1. |
| `whydidyourender.session` | `SessionTag` | spans | The session id, the same one the log and browser console show. |

A render often has more than one cause: an event handler that also calls `StateHasChanged`, or a parent render that
sets parameters while an async lifecycle method is running. The log and the browser console list them all, but
`whydidyourender.trigger` holds one, the first that applies in this order:

1. `first`: the component's first render.
2. `intentional`: a `StateHasChangedIntentionally` call.
3. `event`: an event handler ran.
4. `state_has_changed`: a `StateHasChanged` call.
5. `parameters`: the parent set parameters.
6. `lifecycle`: an async lifecycle method was running or had just finished.
7. `none`: nothing the tracker saw.

## When nothing shows up

First, where to look:

- **Components that run on the server:** the server's log and the browser console.
- **WebAssembly:** the browser console, where `ILogger` writes too. The server's log only gets the prerendering.
- **MAUI:** the debugger's Output window for `ILogger`, and the WebView's developer tools for the browser console. You
  have to [turn on both](getting-started.md#maui-hybrid).

Clear any filter in the browser's console. Then find what you see below, and go down its list: the likeliest cause comes
first. Where there's an event id, the library logs it through `ILogger`, under `Blazor.WhyDidYouRender`.

### Nothing in the log or the browser console

1. **The component isn't tracked.** It has to [inherit `TrackedComponentBase`](getting-started.md#track-a-component) or
   [host a tracker](getting-started.md#components-that-already-have-a-base-class). An `@inherits` line in an
   `_Imports.razor` only covers that folder and the ones below it.
2. **WhyDidYouRender isn't registered where the component runs.** One that runs in WebAssembly needs
   `AddWhyDidYouRender` in the [`.Client` project](getting-started.md#blazor-web-app) too. If you register it
   [only in development](getting-started.md#only-in-development), check which environment the app runs in.
3. **The log level hides it, and the browser console is empty too.** Most renders log as Information, so
   `"Default": "Warning"` hides them, and event id 1106 with them. The browser console gets nothing from a static page,
   from a server outside Development, or with `Output` at `Console`. So go through both lists below.
4. **The [settings](configuration.md#settings) leave it out.** `Enabled` is `false`, the component is on an exclude list,
   or there's an include list it isn't on. `Output` set to `None` logs event id 1202.
5. **The settings are wrong.** In WebAssembly and MAUI that turns tracking off (event id 1200). A server
   [doesn't start](configuration.md#settings-that-cant-mean-anything).
6. **Tracking failed for that component** (event id 1100).
7. **The app is compiled with Native AOT** (event id 1107). Use `dotnet run` to track it.

Can't tell which? Remove any log level for `Blazor.WhyDidYouRender.Renders`, since the more specific one wins. Then set
the level of `Blazor.WhyDidYouRender` to `Debug` and load the page again. On a server, that goes
[in `appsettings.json`](configuration.md#fewer-log-lines). In WebAssembly and MAUI, it's
`builder.Logging.AddFilter("Blazor.WhyDidYouRender", LogLevel.Debug);`, and in WebAssembly the browser's console also has
to show the Verbose level, which Chromium's dev tools hide at first.

- **Renders show up in the log:** the level was the cause.
- **Only "session started" does** (event id 1000): it's registered and the component is tracked, so it's the settings or
  `Output`.
- **Not even that:** it's one of the first two.

### In the log, but not in the browser console

1. **The `.Client` project doesn't register it.** A component that runs in WebAssembly is prerendered on the server, which
   logs its first render, and then nothing tracks it in the browser. Call `AddWhyDidYouRender` in
   [both projects](getting-started.md#blazor-web-app). With Interactive Auto, the browser console works until the component
   switches to WebAssembly, usually on the next visit.
2. **The page isn't interactive.** Static and prerendered renders [only reach the server's log](#what-doesnt-reach-the-browser).
3. **The server isn't in Development** (event id 1106, which needs the Information level). See [Privacy](configuration.md#privacy).
4. **The browser's console hides it.** Clear its text filter, and show every level: most renders aren't warnings.
5. **`Output` doesn't include `BrowserConsole`.**
6. **The script couldn't load** (event id 1102). See [above](#when-the-browser-console-script-cant-load).
7. **The output failed and turned itself off** (event id 1101 or 1103). Reloading the page starts a new session, with the
   output on again.

### In the browser console, but not in the log

1. **The component runs in WebAssembly.** The server's log only gets its prerendering, if the server registers
   WhyDidYouRender too. With `Output` at `Both`, its renders in the browser
   [aren't log lines](#when-the-browser-console-script-cant-load) either.
2. **The log level is too high.** Most renders log as Information, so `"Default": "Warning"` only leaves the avoidable and
   frequent ones. [Fewer log lines](configuration.md#fewer-log-lines) has the categories to set.
3. **`Output` doesn't include `Console`.**
