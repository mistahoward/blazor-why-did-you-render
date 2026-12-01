# What WhyDidYouRender prints

> This page is a draft of the 4.0 output reference. The browser console examples are pinned by
> `BrowserConsoleContractTests` in `tests/Blazor.WhyDidYouRender.E2E`, so if the wording changes, change both.
> Times and session ids vary from run to run.

Every render of a tracked component is reported once, with a verdict, the reason for it, and what asked for the
render. It goes to up to three outputs, picked with the `Output` setting:

- **`Console`:** one log line per render through `ILogger`.
- **`BrowserConsole`:** one collapsed group per render in the user's own browser console.
- **`OpenTelemetry`:** metrics, and spans if you ask for them.

## Verdicts

| Verdict | Meaning |
| --- | --- |
| `first render` | The component's first render, the baseline later renders are compared with. |
| `necessary` | Something the component shows changed: a parameter, or a field it tracks. Or the component asked for the render with `StateHasChangedIntentionally()`, which says so instead. |
| `avoidable` | Nothing it tracks changed, and it could see everything that could have. |
| `can't tell` | It can't see inside something that might have changed, such as a mutable object or a `RenderFragment`. It's never called avoidable then. |

## Log lines

Renders log under the `Blazor.WhyDidYouRender.Renders` category, one line each:

```text
{Component} render #{N}: {verdict} — {why} [{what asked for it}] ({time}) [session {id}]
```

Avoidable and frequent renders log as warnings, the rest as information. The library's own problems log under
`Blazor.WhyDidYouRender`, so you can set the two levels separately.

```text
Counter render #1: first render — the baseline later renders are compared with [parameters set] (0.8 ms) [session 1a2b3c4d]
Counter render #2: necessary — _currentCount changed [event: IncrementCount] (0.1 ms) [session 1a2b3c4d]
AvoidableChild render #2: avoidable — the parent re-rendered and passed the same values [parameters set (1)] (0.1 ms) [session 1a2b3c4d]
Batched render #2: necessary — _clicks changed [event: ClickThreeTimesOver, 3 StateHasChanged → 1 render] (0.1 ms) [session 1a2b3c4d]
```

A component that calls `StateHasChanged` from a background thread gets one warning, the first time (event id 2100):

```text
Ticker called StateHasChanged from a background thread. Blazor only renders a component from its renderer's thread. Use await InvokeAsync(StateHasChanged) instead: called directly from another thread, StateHasChanged throws, or does nothing at all when a render is already queued. [session 1a2b3c4d]
```

`Verbosity` changes how much each line says:

- **`Minimal`:** `Counter render #2: necessary [session 1a2b3c4d]`.
- **`Normal`** (the default): as above.
- **`Verbose`:** the changes follow the time: `Counter render #2: necessary — _currentCount changed [event: IncrementCount] (0.1 ms); _currentCount: 0 → 1 [session 1a2b3c4d]`.

## Browser console

Each render is one collapsed group in the browser console of the user whose render it was. Other users' renders
never show up there. The title has the verdict, colored by verdict, and the time it took. Inside, in this order:

1. why it got that verdict;
2. what asked for the render;
3. a table of what changed;
4. a tip, when there's one worth giving;
5. the session id and the renderer that drew it.

A click on a counter, in Interactive Server:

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

A child that its parent rendered again with the same object parameter:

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

Three `StateHasChanged` calls in one click handler, which Blazor renders once:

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

A render asked for with `StateHasChangedIntentionally()`:

```text
▶ [WhyDidYouRender] TaskBoard render #3 necessary (0.1 ms)
    asked for with StateHasChangedIntentionally, so it isn't judged
    Asked for by: StateHasChanged, marked intentional
    session 1a2b3c4d · Server
```

The background-thread warning is a `console.warn` of its own, not a group:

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

- **Prerendered and static renders.** They happen on the server before there's a browser connection, so they're
  only in the server log. The browser's first group is the first interactive render.
- **Renders while the browser can't be reached.** Output pauses and, once the browser is back, says how many it
  missed:

  ```text
  [WhyDidYouRender] 12 render event(s) weren't shown: the browser couldn't be reached, or too many arrived at once.
  ```

Pausing and resuming an Interactive Server circuit starts a new session, with a new id.

## OpenTelemetry

Every name is a constant on `WhyDidYouRenderTelemetry`.

- **Meter `Blazor.WhyDidYouRender`:**
  - `blazor.whydidyourender.renders` counts renders, tagged with `blazor.component`, `whydidyourender.trigger`
    (`first`, `intentional`, `event`, `state_has_changed`, `parameters`, `lifecycle` or `none`) and `whydidyourender.verdict`.
  - `blazor.whydidyourender.render.duration` records render time in seconds.
  - `blazor.whydidyourender.warnings` counts warnings, tagged with `blazor.component` and `whydidyourender.warning`
    (`state_has_changed_off_renderer_thread`).
- **ActivitySource `Blazor.WhyDidYouRender`:** a `WhyDidYouRender.Render` span per render, only when
  `OpenTelemetrySpans` asks for them (`Avoidable` or `All`). Each span is its own trace, linked to whatever was
  running when the render happened.
