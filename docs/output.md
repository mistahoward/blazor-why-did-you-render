# What WhyDidYouRender prints

Times and session ids in the examples change from run to run.

Every render of a tracked component gets reported once, with a verdict, the reason for it, and what asked for the
render. It can go to up to three outputs, which you pick with the `Output` setting:

- **`Console`:** one log line per render through `ILogger`.
- **`BrowserConsole`:** one collapsed group per render in the user's own browser console.
- **`OpenTelemetry`:** metrics, plus spans if you ask for them.

## Verdicts

| Verdict | Meaning |
| --- | --- |
| `first render` | The component's first render, the baseline later renders are compared with. |
| `necessary` | Something the component shows changed: a parameter, or a field it tracks. Or the component asked for the render with `StateHasChangedIntentionally()`, which says so instead. |
| `avoidable` | Nothing it tracks changed, and it could see everything that could have. |
| `can't tell` | It can't see inside something that might have changed, like a mutable object, an injected service or a `RenderFragment`. It's never called avoidable then. |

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
| 1100 | Warning | `Blazor.WhyDidYouRender` | Tracking failed for a component instance, and stopped for it alone. |
| 1101 | Warning | `Blazor.WhyDidYouRender` | An output failed, and is off for that session. |
| 1102 | Warning | `Blazor.WhyDidYouRender` | The browser console script couldn't load. |
| 1103 | Warning | `Blazor.WhyDidYouRender` | The browser console output failed, and is off for that session. |
| 1104 | Debug | `Blazor.WhyDidYouRender` | The browser couldn't be reached, so browser output paused. |
| 1105 | Debug | `Blazor.WhyDidYouRender` | A session has no browser console output, and why. |
| 1106 | Information | `Blazor.WhyDidYouRender` | A server outside Development is keeping the browser console off. Logged once. |
| 1200 | Error | `Blazor.WhyDidYouRender` | The settings are invalid, so tracking is off. |
| 1201 | Warning | `Blazor.WhyDidYouRender` | Reloaded settings are invalid, so the previous ones stay. |
| 1202 | Warning | `Blazor.WhyDidYouRender` | A setting is probably not what you meant, or is a 3.x setting. |
| 2000 | Information or Warning | `Blazor.WhyDidYouRender.Renders` | A render. |
| 2100 | Warning | `Blazor.WhyDidYouRender.Renders` | `StateHasChanged` was called from a background thread. |

```text
Counter render #1: first render — the baseline later renders are compared with [parameters set] (0.8 ms) [session 1a2b3c4d]
Counter render #2: necessary — _currentCount changed [event: IncrementCount] (0.1 ms) [session 1a2b3c4d]
AvoidableChild render #2: avoidable — the parent re-rendered and passed the same values [parameters set (1)] (0.1 ms) [session 1a2b3c4d]
Batched render #2: necessary — _clicks changed [event: ClickThreeTimesOver, 3 StateHasChanged → 1 render] (0.1 ms) [session 1a2b3c4d]
```

A component that calls `StateHasChanged` from a background thread gets one warning, the first time it happens (event
id 2100):

```text
Ticker called StateHasChanged from a background thread. Blazor only renders a component from its renderer's thread. Use await InvokeAsync(StateHasChanged) instead: called directly from another thread, StateHasChanged throws, or does nothing at all when a render is already queued. [session 1a2b3c4d]
```

`Verbosity` changes how much each line says:

- **`Minimal`:** `Counter render #2: necessary [session 1a2b3c4d]`.
- **`Normal`** (the default): like the lines above.
- **`Verbose`:** the changes come after the time: `Counter render #2: necessary — _currentCount changed [event: IncrementCount] (0.1 ms); _currentCount: 0 → 1 [session 1a2b3c4d]`.

## Browser console

Each render is one collapsed group, in the browser console of the user whose render it was. Other users' renders never
show up there. On Server the values in it are server memory, so a server outside the Development environment keeps it
off unless you set `AllowBrowserConsoleOutsideDevelopment`; see [Privacy](configuration.md#privacy). The title has the
verdict, colored by verdict, and how long it took. Inside, in this order:

1. why it got that verdict;
2. what asked for the render;
3. a table of what changed;
4. a tip, when there's one worth giving;
5. the session id and the renderer that drew it.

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
    Tip: Blazor re-renders a child whenever its parent renders if any parameter is an object, EventCallback or RenderFragment. If this render is expensive, override ShouldRender.
    session 1a2b3c4d · Server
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
    Tip: If an injected service doesn't change what this component shows, declare it with [Inject, IgnoreState].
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
    │ 0       │ parameter │ ValueChanged │ (EventCallback<String>) │ (EventCallback<String>) │ unchanged            │
    │ 1       │ parameter │ Value        │ "a"                     │ "ab"                    │ set by the component │
    └─────────┴───────────┴──────────────┴─────────────────────────┴─────────────────────────┴──────────────────────┘
    session 1a2b3c4d · Server
```

A render asked for with `StateHasChangedIntentionally()`:

```text
▶ [WhyDidYouRender] TaskBoard render #3 necessary (0.1 ms)
    asked for with StateHasChangedIntentionally, so it isn't judged
    Asked for by: StateHasChanged, marked intentional
    session 1a2b3c4d · Server
```

The background-thread warning is its own `console.warn`, not a group:

```text
⚠ [WhyDidYouRender] Ticker called StateHasChanged from a background thread
  Blazor only renders a component from its renderer's thread. Use await InvokeAsync(StateHasChanged) instead: called directly from another thread, StateHasChanged throws, or does nothing at all when a render is already queued.
  session 1a2b3c4d · Server
```

At `Minimal` verbosity, each render is one line instead of a group:

```text
[WhyDidYouRender] Counter render #2 necessary (0.1 ms)
```

### What doesn't reach the browser

- **Prerendered and static renders.** They happen on the server before there's a browser connection, so they only
  show up in the server log. The browser's first group is the first interactive render.
- **Renders while the browser can't be reached.** Output pauses, and once the browser is back it tells you how many
  it missed:

  ```text
  [WhyDidYouRender] 12 render event(s) weren't shown: the browser couldn't be reached, or too many arrived at once.
  ```

Pausing and resuming an Interactive Server circuit starts a new session, with a new id.

## OpenTelemetry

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
sets parameters while a lifecycle method finishes. The log and the browser console list them all, but
`whydidyourender.trigger` holds one, the first that applies in this order:

1. `first`: the component's first render.
2. `intentional`: a `StateHasChangedIntentionally` call.
3. `event`: an event handler ran.
4. `state_has_changed`: a `StateHasChanged` call.
5. `parameters`: the parent set parameters.
6. `lifecycle`: an async lifecycle method finished.
7. `none`: nothing the tracker saw.
