# E2E tests

Playwright tests that drive [`Blazor.WhyDidYouRender.E2E.App`](../Blazor.WhyDidYouRender.E2E.App) in a real Chromium, in every render mode.

## Running them

```cmd
dotnet test tests\Blazor.WhyDidYouRender.E2E
```

That's all. The test fixture hosts the app on Kestrel inside the test process, on a random port, and installs the Chromium build Playwright needs the first time (into `%LOCALAPPDATA%\ms-playwright`, shared with any other Playwright project on the machine). A full run takes about a minute.

### Against a published build

CI also runs them against a published build of the app, whose WebAssembly client is trimmed the way apps ship it. To do the same locally, publish and start the app in one Command Prompt:

```cmd
dotnet publish tests\Blazor.WhyDidYouRender.E2E.App -c Release -o %TEMP%\e2e-app
```

```cmd
start "e2e-app" /D "%TEMP%\e2e-app" dotnet Blazor.WhyDidYouRender.E2E.App.dll --urls http://127.0.0.1:5280
```

Then point the tests at it with `E2E_APP_URL`:

```cmd
set E2E_APP_URL=http://127.0.0.1:5280
```

```cmd
dotnet test tests\Blazor.WhyDidYouRender.E2E -c Release
```

The tests can't read that app's log from another process, so `AssertNoErrorsAsync` skips its server-log check, and the `HarnessSelfTests` test for that check is skipped. Another test there fails if the app was published without trimming this library. Look in the app's window for `warn: Blazor.WhyDidYouRender[...]` lines instead; CI does that with `grep`. Close the window to stop the app, and run `set E2E_APP_URL=` to go back to the in-process app.

## How they work

- **One app, one browser.** `E2EAppFixture` starts the app and Chromium once for the whole run. Every test gets a fresh browser context, so cookies, storage and circuits never carry over. Tests run one at a time so their server logs don't mix.
- **Every scenario in every render mode.** The app serves `/e2e/{mode}/{scenario}`, where mode is `static`, `server`, `wasm` or `auto`. Scenario components live in the `.Client` project so the same component runs in all four. Add a scenario there, then a `case` in `ScenarioHost.razor`. `routed-page` is the exception: it's a page itself, with a class and a route per mode in `RoutedPages.cs`.
- **Auto both ways.** Auto runs on WebAssembly only when `blazor.web.js` finds the runtime already cached (its `blazor-resource-hash` entry in localStorage), so in a fresh context it's always Server. The tests' `auto-cached` mode first loads a WebAssembly page in another tab of the same context, then opens the Auto page and expects WebAssembly; plain `auto` expects Server.
- **No clicking too early.** `OpenScenarioAsync` waits until the scenario's `data-interactive` attribute is `true`, then checks `data-renderer` is the renderer the mode asked for.
- **The console as people see it.** Playwright reports a console message's raw arguments, format string and styles included. `ConsoleEntry` reads the arguments as each message arrives and formats them the way the browser does (`%s` replaced, `%c` dropped), so the tests compare exactly what a developer sees. `WaitForGroupAsync` waits for a whole render group, up to its `groupEnd`.
- **The output is pinned.** `BrowserConsoleContractTests` checks the exact wording, order and change table of each scenario's console groups. `docs/output.md` shows the same output to readers, so change both together.
- **Every test ends with `AssertNoErrorsAsync`.** It fails on uncaught page errors, console errors, Blazor's error UI, or anything at Warning or above from the library's own `Blazor.WhyDidYouRender` log category, in the server log (captured with `FakeLogger`) or in the browser console, where WebAssembly's logger writes `warn: Blazor.WhyDidYouRender[...]`. Render entries are left out, because an avoidable render logs as a warning on purpose. `HarnessSelfTests` proves that log capture really sees the library's records, that a library warning in WebAssembly's console fails the check, and that a render warning there doesn't (the `library-warning` scenario exists only for these).

## When a test fails

The failing test's Playwright trace is saved to `bin\<Configuration>\net10.0\playwright-traces\`. In CI it's uploaded as the `playwright-traces` artifact. Open a trace by dropping the zip on <https://trace.playwright.dev>; it loads in your browser and isn't uploaded anywhere. It shows each step, the DOM, screenshots and the console.

## Why xUnit v3 on VSTest

This project uses xUnit v3, so the fixture can ask whether a test failed (`TestContext.Current.TestState`) and keep only failing tests' traces. The unit tests are still on xUnit v2 and VSTest. xUnit v3 defaults to Microsoft.Testing.Platform, which .NET 10's `dotnet test` won't run alongside VSTest, so the csproj sets `IsTestingPlatformApplication` to false and `dotnet test` covers the whole repo.
