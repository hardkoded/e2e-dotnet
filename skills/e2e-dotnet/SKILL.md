---
name: e2e-dotnet
description: Writes, runs, and debugs end-to-end tests for web apps with the .NET port of e2e (NuGet packages E2E, E2E.NUnit, E2E.XUnit.V3, E2E.TUnit, E2E.Cli), which mixes Agent.ActAsync goals with exact locator assertions in Chromium. Also drives a project's running app live over the e2e MCP server to look at a screen, check a UI change, take a screenshot, and try a locator. Use when adding an E2E test, setting up e2e.config.json or a model provider, checking a change in the running app, or fixing a failing agent step, locator expectation, or replay-cache miss.
---

# e2e for .NET

An `E2ETest` opens the app in Chromium. `Agent.ActAsync` drives one goal with
a model; `Agent.AssertAsync`, `Agent.WaitForAsync`, and `Agent.ExtractAsync`
judge the screen. `Screen`, `App`, `WebContext`, and `Expect` make exact
An `E2ETest` opens the app in Chromium. `Agent.ActAsync` drives one goal with
a model; `Agent.AssertAsync`, `Agent.WaitForAsync`, and `Agent.ExtractAsync`
judge the screen. `Screen`, `App`, `WebContext`, and `Expect` make exact
interactions and checks without a model. A passing `Agent.ActAsync` step
records its replay checks and replays without a model call when they hold; a
passing assertion can reuse its checks when the observation matches. A
`pattern` check's `{integer}` or `{positive}` number may have thousands
separators, such as `1,012`. Replay waits for an alert the last action
answered to fade.

## Start here: pick the reference for the job

Read the one reference that matches the request before doing anything else.
Each stands on its own; a reference names another topic only for a side
trip. Commands in this skill use the installed `e2e` tool, which stops
instead of downloading a missing e2e.
The installed tool prints the same text with `e2e guide <topic>`
(`e2e guide` alone prints this page), and `e2e mcp` serves it as
`e2e://guide/<topic>`, and `e2e session` drives the same live
session from a shell without an MCP client. Differences from the TypeScript
[e2e-inc/e2e](https://github.com/e2e-inc/e2e) are listed in
`COMPATIBILITY.md` in the e2e-dotnet repo.

| When you are | Topic | Read |
| --- | --- | --- |
| Adding e2e, writing `e2e.config.json`, signing in to a model, picking a provider, `e2e init`, `e2e doctor` | `setup` | [references/setup.md](references/setup.md) |
| Driving the running app live, checking a UI change, taking screenshots, trying locators, writing lines over `e2e mcp` or `e2e session` | `mcp` | [references/mcp.md](references/mcp.md) |
| Writing or fixing a test (fixture members, locators, actions, matchers, `WebContext`, popups and windows, downloads, uploads) | `writing-tests` | [references/writing-tests.md](references/writing-tests.md) |
| Writing a test with NUnit | `writing-tests-nunit` | [references/writing-tests-nunit.md](references/writing-tests-nunit.md) |
| Writing a test with TUnit | `writing-tests-tunit` | [references/writing-tests-tunit.md](references/writing-tests-tunit.md) |
| Writing a test with xUnit v3 | `writing-tests-xunit` | [references/writing-tests-xunit.md](references/writing-tests-xunit.md) |
| Adding `Agent` steps, picking models, budgets, the replay cache, executors, project tools, replay after caught failures or provider outages in a standalone `Launch.LaunchAsync` (an engine failure in an agent step is an `AgentException` with the engine error as `InnerException`) | `agent` | [references/agent.md](references/agent.md) |
| Running tests, `e2e` CLI flags, CI, reporters, `report.json`, exit codes, filters, `--last-failed` | `running` | [references/running.md](references/running.md) |
| Fixing a failed run: trace page, error codes, a visible browser, replay misses, every model call | `debugging` | [references/debugging.md](references/debugging.md) |
| Exploring an app toward a goal without a test file (`e2e explore`) | `explore` | [references/explore.md](references/explore.md) |
| Driving a browser, device, or Mac app from plain code, or from a test runner with no adapter (`Launch`) | `host` | [references/host.md](references/host.md) |
| Testing an iOS or Android app (`MobileEngine`, `Device` context members, `MobileContext`, hosted devices; parallel `MobileAppTest` fixtures on `MobileOptions.Devices` lease one device each and swap a held device for the next free pool entry) | `mobile` | [references/mobile.md](references/mobile.md) |
| Testing an iOS or Android app with the experimental managed engine (`E2E.MobileExperimental`, `E2E.MobileExperimental.NUnit`/`.XUnit.V3`/`.TUnit` `MobileAppTest`; no daemon, no Rust) | `mobile` (Mobile experimental section) | [references/mobile.md](references/mobile.md#mobile-experimental-e2emobileexperimental) |
| Testing a Windows desktop app (`WinAppEngine`, `WinAppTest`; a key press waits for a window a dialog disabled, then fails with `NOT_ACTIONABLE`) | `windows` | [references/windows.md](references/windows.md) |
| Testing a native macOS app, or a Windows app on the desktop engine (`DesktopEngine`, `DesktopTest`); on macOS, Select All, Copy, Cut, and Paste work in a focused text field in the background without touching your clipboard, and a session's Copy or Cut key saves your clipboard and puts it back when the session ends | `macos` | [references/macos.md](references/macos.md) |
| Testing an Electron app (`ElectronEngine`, `ElectronTest`, `ElectronContext`) | `setup` | [references/setup.md](references/setup.md#electron-targets) |
| Asked to bug bash or hunt for bugs | `bug-bash` | [references/bug-bash.md](references/bug-bash.md) |

A breaking engine change: `MobilePrepareResult` carries `Resources` — each a
`MobileResource` with its `Binding`, `Session`, and `ReceiptDir` — in place of
the old `Env` dictionary. See the mobile reference, "Choosing a device".

References keep the rules and point to the docs for full API tables. A
pointer such as `Full reference: docs/reference/cli.mdx.` names a page of the
docs site: it is `docs-site/src/content/docs/reference/cli.mdx` in the
e2e-dotnet repo and online at https://www.hardkoded.com/e2e-dotnet/reference/cli/.
Pages under `docs/api/` are the generated API reference. Read the page only
when you need an option, matcher, or flag the reference does not show. Details
the references leave out live in the docs pages `reference/config` (targets,
secrets, reporters (a terminal reporter overrides `Reporter.Interactive`; without one the run prints its run errors to stderr; a reporter gets what a test writes to `Console.Out`/`Error` as a redacted `OutputEvent`, and the test framework still gets the text as written; what a reporter or test filter prints is redacted too, as an `OutputEvent` with no `Target`, as is the `reporter "…" threw` line; what a hook prints, what a reporter's timer or task prints after the run, and the warning for a failed hook are redacted and not told; `Reporter.OnSummaryAsync` runs last with every reporter's summary rows, and what it prints is redacted and stays on its stream, so a reporter can print a document to stdout), the artifact store), `reference/test-behavior`
(waits, scrolling, engine failures, URL patterns, expected failures),
`reference/agent` (instructions, point tools, hooks, custom models, action tools,
judgments), `features/project-tools`, `features/custom-executors`,
`reference/engine`, and `features/caching` (replay cache details are in `reference/config`).

Writing your own engine (`reference/engine`): a session is built over the
`EngineSessionHandle` the engine opens, so `EngineSessionOptions.Engine` takes
that handle (with `EngineName` for messages), not an `EngineHandle`; wrap one
with `EngineHandleBridge.ToSessionHandle`. A target or a launch refuses an
engine whose `Name`, `Version`, or `Platform` is blank, or whose `AppIdentity` is
null (`INVALID_CONFIG` for a target, `INVALID_ARGUMENT` for a launch).
`EngineArtifacts.Screenshot` returns
a `Blob`, not bytes. `switchTab` and `closeTab` come from a handle's `Screens`.
A handle's `Extend` adds its own members, recorded steps and agent tools: a test
reads them as `context.Members<T>()`, `app.Members<T>()` (from `EngineExtension.App`) and
`Expect.Of<TSurface>(member)`. `Launch.LaunchAsync` runs `Extend` as it opens a
context, so one that throws fails the launch. `EngineExtension.Keyboard` builds each screen's
`screen.Keyboard` from core's: derive from `Keyboard` and override a key.
On the web engine `Screen.Keyboard` is a `WebKeyboard`: `PressAsync` takes
Playwright's key names (an unknown key is `INVALID_ARGUMENT`), `DownAsync(key)`
holds a key until `UpAsync(key)` or a press that names it, `InsertTextAsync(text)` inserts text with an
`input` event and no key events, and `new WebTypeOptions { Delay = ... }` on
`TypeAsync` paces typing on the test's budget (`screen.keyboard.type`). `WebContext.Keyboard`
(`BrowserKeyboard`) takes Playwright's key names and refuses an unknown key with `INVALID_ARGUMENT` as well. On Electron,
`((ElectronKeyboard)Screen.Keyboard).TypeAsync(text, new ElectronTypeOptions { Delay = ... })`
waits between keys and runs paced typing on the test's timeout.
`Keyboard.TypeAsync(Secret)` and `PressAsync(Secret)` throw `POLICY_DENIED`: fill a
secret into a field with `Locator.FillAsync(Secret)`. `FillAsync` of a null string, such as an unset
environment variable, fails with `INVALID_ARGUMENT` before any action. On the web engine a tap,
hover, long press, drag or check inside a hidden frame waits for the frame to
show, and a pointer action at a point sends it unrounded. Every
step an extension builds fails first with a pending `error` event of the handle.
A background `error` event can fail a call already in progress; otherwise the
next call into that context fails before it reaches the engine, and one still
pending at `CloseAsync()` fails the close.

Two sibling skills install with `npx skills add hardkoded/e2e-dotnet --skill <name>`.
`create-verification-skill` writes a project-local `verify-<app>` skill.
`migrate-to-e2e` moves an existing Playwright .NET, Selenium .NET, Appium,
Cypress, Detox, Maestro, or TesterArmy suite to e2e one slice at a time.

An engine's start reads the IDs currently reserved for it with
`EngineStartOptions<TWorkerData>.GetReservedResources` (or
`EngineInitInfo.GetReservedResources`), passing the start's signal, each time
it needs an extra resource; leased devices never query local reservations.
`EnginePrepareResult.Limit` caps how many runtimes the target runs at once
(`0` or more); a dedicated context refuses when the limit is full
(`UNSUPPORTED_CAPABILITY` when scheduled workers hold it, a retryable
`ENGINE_FAILURE` when another dedicated host does).

A run with several targets prepares the engine of every target a test selects
before the first target runs, so a guest opened on another target
(`LaunchAsync` with `Target`) sees the ids that target's run-level
prepare reserved. Each target is prepared and finished on its own, even when two
targets run on one engine object, and its worker shuts down after its tests.

A run and `e2e explore` prepare the engines while the services start. A failure
of either cancels the other, is a run error, and no test runs.

## Workflow

1. Look at what exists: `e2e.config.json`, a test project that references
   `E2E.NUnit`, `E2E.XUnit.V3`, or `E2E.TUnit`, and the tests, helpers, and
   page objects. Reuse them. Nothing there and e2e was asked for: read `setup`.
2. Read the one matching reference (`writing-tests`: "Structure", "Cases", and
   "Review" first, then only the API sections you need). With a connected
   `e2e mcp` server, write each line as you walk the flow (topic `mcp`).
3. Shape the class: one test class per feature, one test method per behavior,
   arrange, act, assert with every `Expect.That` and `Agent.AssertAsync` last.
   When a model or executor is configured on the default agent (or a named
   agent), write user flows with `Agent.ActAsync` (values in `Params`) and
   reserve `Screen` actions for low-level mechanics, sign-in setup, or a
   config with no model. Never assert mid-way: use `WaitForAsync()` on a
   narrowed locator. Own server data and cleanup in the framework's setup and
   teardown (`try`/`finally`).
4. Audit every test before running it:
   - **One behavior per test**, no undone actions, no unchecked screens.
   - **Second item shown, never the first:** a test that removes, edits, or
     toggles one list item adds two (`A`, then `B`), acts on the second item
     shown, and checks the first is unchanged.
   - **List checks:** wait for the list or table to finish loading, then
     check the rows within it. Check order only when required. For a full
     list comparison, count how many times each row appears (topic
     `writing-tests`, Locators, Reads, and Expect).
   - **No mid-test assertions:** every check sits at the end.
   - **Every test runs alone:** it passes by its filter, twice in a row.
5. Run only the test you edit:
   `dotnet test --filter "FullyQualifiedName~<Class>.<Method>"`, with
   `"actionTimeout": 5000` in the config and the replay cache on. Once green,
   drop `actionTimeout` and run once with `E2E_NO_CACHE=1`. Agent steps need a
   model and its authentication. Take `[Retry]` off while you iterate.
6. On failure, fix from the exception's `Code` and `Details` and
   `.e2e/results/<result>/trace.md` (`## Screen at failure`) first (topic
   `debugging`). On the web engine the page also lists each step's requests,
   with the start of a 4xx or 5xx body (kept only with a kept trace); fix every line that evidence covers, not only the failed one.
   Look live over `e2e mcp` only for a screen the evidence leaves out; never
   re-walk the flow from the start. If a server exits on its own while
   sessions are open, `e2e mcp` logs a warning and starts it again for the next
   session; reopen the older sessions to reach the restarted app (topic `mcp`).

## Rules

- **Several targets:** a test class names its own by overriding `TargetName`,
  or gets it from a constructor argument the framework passes it (NUnit's
  `[TestFixture(...)]`/`[TestFixtureSource]`, TUnit's `[Arguments]` and data
  sources, or the type a generic class was closed with), which runs the class
  once per target. A setup test and the tests that restore its session run on
  the same target, or a selecting run fails with `COLLECTION_ERROR`. Each
  attempt's result row and artifact directory name its target, so a test on two
  targets keeps two rows and two directories; each target a test is left out on
  (a filter, `--last-failed`, `[Fixme]`) has its own skipped row, with the `id`,
  `titlePath`, and `file` of the executed one, and only that target's instance
  skips, except a pair whose test is a setup test, which has no skipped row
  (topic `writing-tests`, "Scope a test to targets").
- **No unsolicited setup:** ask before adding e2e if it was not requested.
- **Locators and waits:** text matches are exact; two matches fail with
  `LOCATOR_AMBIGUOUS` (narrow it, or `Filter(...)`). Actions wait and `Expect`
  retries; `CountAsync` and `IsVisibleAsync` read at once. Never sleep.
  On a web page, or Electron, `GetByLabel` matches an `aria-label`, an
  `aria-labelledby` target, or a `<label>`, not a button's own text. An
  exact label query also matches the label text with zero-width spaces
  (U+200B) and soft hyphens (U+00AD) removed, as e2e-inc/e2e#3624 does.
  A role query's `Checked` and `Disabled` read the matched element's own state:
  an icon inside a disabled button matches `Disabled = false`, though
  `IsDisabledAsync()` on it reads the button.
- **Screenshots and soft checks:** a locator's `ToHaveScreenshotAsync` scrolls
  into view before every capture and compares a match taller than the viewport
  whole (web and Electron); `Mask` there also covers a hidden match that keeps
  its box, outside frames. `MaskRegions` paints over rectangles no locator
  reaches, measured as `Clip` is. An element an animation moves can't be cropped
  or masked: compare a container that holds still, use `MaskRegions`, or stop the
  animation. `E2E_UPDATE_SNAPSHOTS=1` also replaces a stored file that is not a
  readable PNG; `.Not`, or a file that cannot be read from disk, still fails with
  `INVALID_ARGUMENT`. An assertion on a locator under a missing frame fails with
  `ASSERTION_FAILED`. `Expect.Soft(locator)` keeps `LOCATOR_AMBIGUOUS` too
  (topic `writing-tests`). A kept soft failure fails the test, also when an NUnit test
  calls `Assert.Pass`, `Assert.Ignore`, or `Assert.Inconclusive` after it.
- **Popups and windows:** `Screen` and `App` stay on the first tab or window. On a desktop engine, `Screen` stays with the first window even if it briefly disappears from `ScreensAsync()`; a call that names the first screen fails with `ACTION_FAILED` (the first screen, the one `screen` stays on, has closed; `context.screens()` lists the open ones) while the first window is missing, and it works again when the same window id returns. Use `WaitForScreenAsync` (title) to work with another window.
  A popup or a second window is a screen from `Context.Context`
  (`WaitForScreenAsync`, `ScreensAsync`, `NewScreenAsync`); each tab keeps its
  own node references, and a call on a popup runs in the background. The
  agent, `WebContext`, and `Expect.That(WebContext)` act on the active tab, and
  `WebContext.WaitForResponseAsync`, `WaitForRequestAsync`, and
  `WaitForDownloadAsync` hear every tab (topic `writing-tests`, "Popups and
  windows"). A `WebResponse` has `Status`, `Ok` (2xx), and `StatusText` (empty if the server sent none).
- **Page functions, routes, and the clock:** a function given to `EvaluateAsync`
  or an init script with no argument gets one `undefined` argument. An object
  an `EvaluateAsync` result reaches twice arrives as two equal copies; a very
  large result of shared objects is `INVALID_ARGUMENT`. A result that nests
  deeper than 512 levels is read without a depth limit when the target is a
  `JsonElement`, `object`, or `JsonNode`; a typed target is bounded at 512
  levels, so a result nested deeper fails with `EVALUATE_FAILED`. A class
  instance or an object with a custom prototype is `INVALID_ARGUMENT`: copy the
  fields you need into a plain object. A lone surrogate in an argument, also
  inside a parsed `JsonNode` or `JsonElement`, reaches the page as it is. A
  `WaitForRequestAsync` result, and a tracked request once it settles, change to
  the request a route's `ContinueAsync` sent. When a redirect turns a POST that
  `ContinueAsync` sent with headers into a GET, e2e drops the unchanged
  `Content-Type`, `Content-Encoding`, `Content-Language`, and `Content-Location`
  headers copied from `route.Request.Headers`; new or changed values and the
  configured `Headers` stay. The configured `Headers` are scoped to the app's
  origin or the `CredentialOrigins`: each redirect is checked again, a
  redirect that leaves the allowed origins drops them, and a redirect that
  lands on an allowed origin gets them. A header the browser sets itself,
  such as Cookie, Referer, Origin, Host, Proxy-*, or Sec-*, is rejected;
  Sec-GPC and Accept-Encoding are allowed. After a local Chromium crash,
  `App.OpenAsync()` or `Screen.NavigateAsync()` launches a fresh browser with
  empty cookies and storage. `Clock.PauseAtAsync` keeps a `SetFixedTimeAsync` time on an open page.
  `performance.mark` and `measure` are timed on the clock.
  An observation of a web page nested deeper than 1000 JSON levels fails to read.
- **Requests after the fact:** `await using var calls = await WebContext.TrackRequestsAsync("**/api/orders")`
  before the action, then `await calls.WaitForAsync()`, `calls.Count`, or
  `calls.Requests()` after it. Use it for call counts and request bodies instead
  of a `RouteAsync` handler that records.
- **WebMCP:** to list or call the tools a page registers through WebMCP, set
  `WebEngineOptions.WebMcp = true` and use `screen.Members<WebScreenMembers>().WebMcp`
  (`ListToolsAsync`, `CallToolAsync`); the page must be a secure context.
- **Waiting for a URL:** `screen.Members<WebScreenMembers>().WaitForURLAsync(url, timeout)`
  waits for that screen's tab URL, in the background, as upstream's `screen.waitForURL`;
  `WebContext.WaitForURLAsync` waits on the active tab. A string is a URL glob (a
  URL with no wildcard matches exactly), a `Regex` tests the full URL, and the
  default timeout is the test timeout.
- **Drags with the mouse (web):** `DragToAsync` scrolls a drop target that shows into view before the press, and fails `NOT_ACTIONABLE`, with nothing pressed, when the target cannot take the drag then. A drag given up after the press cancels an active HTML5 drag instead of dropping it, and otherwise releases the button off the page, so nothing drops and the pressed source is not clicked. Locate a drop target that stays hidden until the press with `GetByTestId()` or `WebContext.Locator()`, not by role.
- **Appending text (web):** `FocusAsync` and `PressSequentiallyAsync` put the caret at the end of a text field, textarea, or contenteditable element that did not have focus. `email` and `number` inputs have no caret to set.
- **Swipes on a node with the mouse (web):** `Locator.SwipeAsync` waits for the node, scrolls it into view, and wheels `Distance` of its box at a point the wheel reaches, so a scroll container inside the node that covers its centre does not take the wheel. A node with no box on screen fails `NOT_ACTIONABLE`.
- **Touchscreens:** set `WebEngineOptions.Touchscreen = true` (Chromium only; Firefox and WebKit fail with `UNSUPPORTED_CAPABILITY`, and a persistent context fails with `INVALID_CONFIG`) or `ElectronOptions.Touchscreen = true` to emulate a touchscreen. `ClickAsync()`/`DblClickAsync()` stay mouse input while `TapAsync()`, `DoubleTapAsync()`, `CheckAsync()`, `UncheckAsync()`, `LongPressAsync()`, `DragToAsync()`, `SwipeAsync()`, and touch point actions send touch input (topic `writing-tests`, "Actions"; docs references `web` and `electron`). A swipe's first move goes just past the touch slop, as upstream's `panStart` does, and a swipe that ends while the finger still moves lets the page coast on. `Touchscreen = true` also joins the engine's `ReplayProfile()`, so replay-cache entries recorded with touch never serve a mouse target. A custom engine returns the non-secret settings that change what the agent sees from `ReplayProfile(overrides)` (a `JsonObject`, or `null` for the defaults); `overrides` are the launch's own, and an engine that declares no `ReplayProfile` keys its recordings on them.
- **A failed launch:** it throws the failure. If a direct `Launch.LaunchAsync(engine)` cannot clean up either, it throws an `AggregateException` of the failure, then each cleanup failure; the failure's code is in `Data["code"]`, so `catch (E2EException)` does not see that case.
- **Closing launched contexts:** `Launch.LaunchAsync` returns one context; `Launch.Prepare` shares one worker between several.
  Close each context you own (`await using` or `CloseAsync()`): closing one never closes the others, and the worker, the
  engine and the temp artifacts end with the last context to close.
- **Sharing a runtime:** `await using var prepared = Launch.Prepare(engine, new PrepareOptions { App = ... })`, then
  `Launch.LaunchAsync(prepared, new ContextOptions { Name, Storage, Signal, Overrides })` per client. Nothing starts
  before the first launch, closing a context leaves the runtime up, and disposing `prepared` closes everything.
- **Web engine:** `WebEngine.Create(options)` returns the contract-v2 `Engine<WebResource>` (upstream's `web()`), for `Launch.LaunchAsync`, `Launch.Prepare`, and `E2EConfig.WithTarget`; `WebResource` is public (the run, target, slot and slots, and the slot's declared `BrowserLease` in `Lease`, upstream's `lease`; the in-tree path uses its internal `Env` hand-off). The test base classes run it, one per attempt, unless a fixture overrides `CreateEngineDefinition()` (for example with options), `CreateEngineHandle()`, or `CreateEngine()`, which returns null by default. An engine the target declares (`E2EConfig.WithTarget`) takes precedence: the fixture then runs it and calls none of those overrides. `new WebEngineAdapter(options)` is the same engine as an in-tree `IEngine`, kept until `IEngine` is removed. Local `Firefox` and `Webkit` launches are headless only (a headed run fails with `UNSUPPORTED_CAPABILITY`), and Linux WebKit cannot run as root. The v2 engine's browser provider reads the run's `Env` (`LaunchOptions.Env`, `RunOptions.Env`, or a fixture's `RunEnvironment`, else the process environment, as upstream's `process.env`); `WebEngineAdapter` on the in-tree `Launch` path reads `LaunchOptions.Env` and otherwise the process environment.
- **Live Playwright:** `WebEngine.SurfaceOf(context)` gives `Page()` and `Context()` of a Firefox or WebKit context, and
  `null` on Chromium. It bypasses action authorization and replay.
- **Storage:** `Context.Context!.Storage` (`GetAsync()`, `SetAsync(blob)`, `ClearAsync()`) reads, restores, or clears the context's cookies and
  local storage, on a test's own context too. `SetAsync` and `ClearAsync` leave the app closed: call `App.OpenAsync()` next. On a device `ClearAsync` resets the app's
  permissions with its data (on an iOS simulator too: a local or Limrun one keeps notifications, and a runtime that cannot reset them, or a Revyl that
  declines, keeps them all), and the next `App.OpenAsync()` applies the configured permissions again. On a local iOS simulator it also clears a `UserDefaults` value the app wrote just before the call, and empties the app's App Groups, so other apps that share a group lose that data too. On a supported mobile device (a local iOS simulator on macOS, a local Android
  emulator or device, or a leased device whose `IDeviceProvider.Storage` is set) `GetAsync()` reads the app's persisted data and `SetAsync` replaces
  it, so `[E2ESetup]` and `[E2ESession]` work there (topic `mobile`, "Session storage"); a physical iOS device, a remote daemon, an attached
  session, and a provider without `Storage` fail with `UNSUPPORTED_CAPABILITY`.
- **Electron app:** `App.OpenAsync()` launches the app, or keeps the one that runs once a quit it started has ended or been cancelled by the app (an app that opens no inspector is not waited for). `App.OpenAsync(new ElectronAppOpenOptions { Restart = true })` quits it and launches it again on the same data. `ElectronAppOpenOptions` also takes `LaunchArguments`, `Env` and `Cwd`, added to the target's for that one launch (the next launch uses the target's defaults); a running app refuses them without `Restart` with `INVALID_ARGUMENT`. A window that reads `about:blank` counts as loaded only once `Target.getTargetInfo` names that address too. A launch whose engine cannot attach to the app's windows fails at once with `ENGINE_FAILURE` (`could not attach to the app's windows: ...`), unless the window or app closed, which the app's quit reports. A launch that fails before it opens keeps the last stderr line in its failure (only its length when it has no newline and another process still holds stderr open). On Electron, `FillAsync` on an element inside a `contenteditable` editor marked `aria-readonly="true"` fails with `it is read-only`.
- **Video review (experimental):** with the `E2E.VideoReview` package and `using E2E.Experimental.VideoReview;`, `await Expect.That(new VideoWindow(videos, start)).ToPassVideoReviewAsync(new VideoAssertionOptions { Reference = reference, Duration = duration, Native = new NativeReview { Provider = OpenAIProvider.Create(), Model = "gpt-6.3-astra", Prompt = "The panel stays visible.", AllowUnredactedUpload = true } })` (`OpenAIProvider` is in `Vercel.AI.OpenAI`) has a model judge a recorded action against a reference recording. `videos` is the list `StopRecordingAsync` returned, unchanged; it needs `E2E_FFMPEG_PATH`, uploads unmasked video (test apps with test data only), is refused once the process knows an app secret, and never runs inside `ToPassAsync` or `Expect.Poll`. Keep the locator checks beside it.
- **Recording a span:** `Screen.StartRecordingAsync()` and `Screen.StopRecordingAsync()` record one span as video, with the test's `video` off. A stop fails with `ACTION_FAILED` when nothing was shown while recording.
- **API tests:** `Request` (`Context.Request`) sends HTTP calls from a test, each a `resource` step: `GetAsync`, `PostAsync`, and the other shorthands take a path or absolute URL and `APIRequestOptions` (`Json`, `Body` as an `HttpContent`, `Headers`, `Params` or `Query`, `Timeout`, `Redirect`), plus an optional `CancellationToken`. It returns a `Response` at the response headers (`Status`, `Ok`, `StatusText`, `Url`, `Redirected`, `Headers.Get`/`GetSetCookie`, `Body` stream, `Clone()`, `BytesAsync`, `TextAsync`, `JsonAsync<T>`, `BlobAsync`, `FormDataAsync`); read its body once, or `Clone()` it first; check it with `Expect.That(response).ToBeOK()`. `Redirected` is true when at least one redirect hop was followed, even when a redirect loop returns to the requested URL. A failed call throws `APIRequestError` (`ACTION_FAILED`) whose `Kind` is `Network`, `Redirect`, `Timeout`, or `Aborted`. A `CancellationSignal` gives a cancel a reason: the aborted call's `InnerException` holds it by identity, and e2e's failure text and reports omit it (`APIRequestError.ToString()` can still show it). `beforeAll`/`afterAll` and worker fixtures cannot name `Request` (topic `writing-tests`, "API tests").
- **A second user:** `await LaunchAsync(new TestLaunchOptions { Name = "reviewer", Session = "reviewer" })` (`Name` is required; also `E2ESession.LaunchAsync`, and the `launch` fixture of a hook)
  opens another context in the test: its own cookies, `App`, `Screen`, and
  `Agent`. List a saved `Session` with `[E2ESessions("reviewer")]`, else
  `INVALID_CONFIG`; `Storage` (a `Blob`) in place of `Session` restores those
  bytes instead, never both (`INVALID_ARGUMENT`), and `Signal` (a
  `CancellationToken`) cancels the opening and every operation on the context
  (a cancel while the engine prepares waits for the preparation to settle, up to
  `cleanupTimeout`);
  without `Session` or `Storage` the context starts signed out. On a mobile target, pass `Overrides = new MobileLaunchOptions { Device = "iPhone 17 Pro" }` to pick a local device for that context alone. On a web target, `Overrides = new WebLaunchOptions { Viewport, Locale, TimezoneId, DedicatedProcess }` changes those settings for that context alone (`DedicatedProcess = true` launches a browser of its own, closed with it; a persistent context rejects `Locale`/`TimezoneId`; a launch override breaking a `WebEngineOptions` rule is `INVALID_ARGUMENT`). Electron and desktop take no overrides and refuse any (`INVALID_ARGUMENT`). `LaunchAsync` and `Launch.LaunchAsync` copy `Overrides` when called, so changing the object afterwards has no effect. `Target` opens
  it on another configured target (its engine, app, permissions, and services;
  a service it needs that the run did not start is `UNSUPPORTED_CAPABILITY`,
  and `Session` cannot be restored there). `Name` is 1 to
  64 letters, digits, `_`, `-`, `.`, unique in the test whatever the case, never
  `default` or `video`. Its screenshots, downloads, and recordings go under
  `contexts/<name>/` in the attempt directory, and its engine's progress lines
  start with `context "<name>": `. A name is used once per test: it stays
  taken after `CloseAsync()` (`INVALID_ARGUMENT`), and only a context that
  failed before its session opened frees it. It closes with the test, or with
  `CloseAsync()` (the test's own context throws there). Await it: a test that
  returns first fails with `STEP_NOT_AWAITED`, and an opening that rejects
  while the test runs fails it with the opening's own error even when nobody
  awaited it (topic `writing-tests`). A task the body starts and never
  awaits fails the test with its own error when the exception was thrown in
  the test's own code (a task made with `Task.FromException` has no origin and
  does not); it is reported when the garbage collector collects the task, so a
  task kept alive past the test may report later, as a run error
  `UNHANDLED_REJECTION` between tests.
  Its steps, `Screen.StartRecordingAsync` recordings (and hosted links), and
  downloads are in the test's report under its name, kept whatever `video`
  says. An
  unnamed `ToHaveScreenshotAsync` on it is stored as `<title>--<name>-<n>`.
- **Web context:** on a web target `Context.Context` is a `WebContext` (cast it: `var context = (WebContext)session.Context.Context!`), with
  what the browser does flat on it (`GotoAsync`, `CookiesAsync` — on Chromium `SameSite` is null for a cookie without the attribute —, `SetCookiesAsync` — a `url` cookie gets the RFC 6265 default path without its final slash; a malformed cookie, or on Chromium `SameSite = "None"` without an effective `Secure`, is `INVALID_ARGUMENT` and sets nothing —; cookie, init-script, route and unroute calls end at `actionTimeout` with `OPERATION_TIMEOUT` when the browser does not answer, `WaitForDownloadAsync`, `Expect.That(context)`), `Platform` (`"web"`), and
  `Metadata` (`WebMetadata`: browser and version). `E2ETest` has it as `WebContext`
  (`ElectronTest` has `ElectronContext` (dialogs and downloads) and `ElectronApp`
  (data directory, menu, main process), and `MobileAppTest` has
  `MobileContext`; on `DesktopTest` and `ElectronTest` the context itself is
  `WindowContext`; a desktop target adds no members to it, so use
  `Screen.Keyboard` and `App.CloseAsync()`). There is no `browser`, `device`,
  `electron` or `desktop` fixture, and no tabs or window calls beside
  `ScreensAsync` and `WaitForScreenAsync`. Steps are recorded as `context.goto`,
  `context.cookies`, and so on. `WebContext.SetNetworkAsync(WebNetworkState.Offline)`
  takes every tab and service worker offline, and `WebNetworkState.Online`
  restores them; every attempt starts online. `Screen.NavigateAsync()` and the
  first navigation of `App.OpenAsync()` wait for `DOMContentLoaded` by default,
  so a stalled image does not hold them, and then wait up to 150 ms for a
  document's external async scripts to settle while counting the page's own
  history changes from `DOMContentLoaded` on; `Screen.BackAsync()`,
  `WebContext.ForwardAsync()`, and `WebContext.ReloadAsync()` wait for `load`.
  A web screen's own tab is reloaded, moved forward, or sent pointer input with
  `screen.Members<WebScreenMembers>()`: `ReloadAsync()`, `ForwardAsync()`, and
  `Mouse`, whichever tab is active.
  A tab whose renderer crashed fails reads, actions, and input at once with
  "the page crashed" (`ACTION_MAY_HAVE_COMMITTED` for an interrupted input)
  until `Screen.NavigateAsync()` or `ReloadAsync()`, or on Chromium back or
  forward. They give it a new page with the tab's history and, on Chromium,
  its session storage, but no `history.state`. A crashed
  cross-site iframe counts as a crashed tab: reload the page, not the frame.
  While a tab is crashed, the `WebContext` route, media, init script, clock,
  and network calls and `Context.Storage.GetAsync()` fail the same way.
  `SetViewportAsync` refuses a negative size with `INVALID_ARGUMENT`.
  When the tab has no page in that direction, `Screen.BackAsync()` and
  `WebContext.ForwardAsync()` fail and stay on the current URL. A new tab
  keeps `about:blank` in its history, so back from the first loaded page goes
  there instead of failing, except on Firefox, which drops that `about:blank`;
  a tab opened to a URL with `target="_blank"` or `window.open(url)` has no
  entry behind it. A move to an entry that answers `204 No Content` or a
  download fails with `net::ERR_ABORTED` and stays; Firefox and WebKit then
  count the next move from that entry, and on WebKit a forward to the shown
  page reloads it.
- **Window size over CDP:** on a headless Chromium attached over CDP,
  `outerWidth` and `outerHeight` match the viewport. The page's `resize` event
  can still read the larger framed `outerHeight` Playwright sets first; the
  engine fires a second, untrusted `resize` event as best effort once the
  window matches, so store the latest values instead of using `{ once: true }`
  or ignoring untrusted events.
- **Downloads:** `WebContext.WaitForDownloadAsync` and `WaitForDownloadsAsync`
  return the saved file itself: `Path` is its absolute path (there is no
  `AbsolutePath`), with the bytes the app served, and it is deleted when the
  test's context closes. The report keeps a redacted copy as a `download`
  artifact, saved as `downloads/NNN.ext` with only common extensions kept.
  A text download (such as `.txt`, `.md`, `.yaml`, `.xml`, `.svg`, `.js`,
  `.log`, or `.jsonl`) is scanned for secrets; a binary one is kept as served.
  `ElectronContext.WaitForDownloadAsync` does the same: `Path` and `AbsolutePath` are
  the app's own file, and the report keeps its own copy. A name longer than
  255 bytes is shortened on disk, and `SuggestedFilename` keeps it whole.
- **Electron reload and back** fail with `ACTION_FAILED` when the page does not
  load. Input to a window whose renderer crashed fails with `APP_NOT_OPEN`;
  recover it with `ReloadAsync()` or `BackAsync()`.
- **Electron results and failures:** an `EvaluateAsync` result that holds a
  `Map`, `Set`, `Error`, or class instance with no fields is
  `INVALID_ARGUMENT` (a value with `toJSON()` comes back as that). Locator
  reads with no open window fail with `APP_NOT_OPEN`, a download the server
  answers with an error fails its wait with `ACTION_FAILED`, and a video that
  moves to a much larger window goes on in a new part.
  A browser provider that serves `Downloads` gets each file back through
  `ReadAsync(lease, file, context, ct)`; the `BrowserDownloadContext` carries
  `RunId`, `TargetName`, `Env`, and the download's `SuggestedFilename`.
- **Test shape:** one behavior per test, arrange, act, assert with every check
  last. Bad: add, check, mark done, check. Good: two tests, the second adding
  its todo in its arrange block. The exception is a state held between a
  desktop `Mouse.DownAsync()` and `Mouse.UpAsync()`, such as a drag preview.
- **Test isolation:** each test owns its starting state. Clean up shared
  server data in the framework's teardown, never at the end of a test body,
  and never chain tests across shared state.
- **List mutations:** add two items, act on the second shown, check the first.
- **Agent flows and replay:** default to `Agent.ActAsync` for UI actions (data
  in `Params`, `Values.Unique(...)` for fresh field inputs and plain values
  for choices and targets). A passing `ActAsync` records up to six replay
  checks that prove the step worked; end every test that runs a goal with a
  verifying matcher or `Agent.AssertAsync` on the outcome the test guarantees,
  such as a single payment: a passing one after the act keeps its recording
  when a later step fails, across all clients (await concurrent `ActAsync`
  calls before the final check; reads, `Expect.Poll`, and plain-value checks
  confirm nothing). Split `ActAsync` only for a needed screen state, the
  `MaxSteps` or `MaxModelCalls` budget, or a step boundary (topic `agent`). On
  mobile, a replayed `scroll_to({ text })` caps a repeat screen swipe's
  transition wait at 500 ms once a complete screen read shows a new page of
  content (topic `mobile`). The ACP and decision executors record checks too
  (topic `agent`).
- **Secrets:** never in test code. Declare them under `secrets` or
  `credentials` (in a program, `LaunchOptions.Secrets`, where a `null` entry reads `E2E_SECRET_<NAME>`, or `SecretProviders` for a value computed at fill time, read with `context.Secrets.Get(name)`) and hand `Secrets.Get(name)` or `Credentials.User(name)` only
  to `FillAsync` or `ActOptions.Params`.
  Keep tags (categories, traits) free of secrets: a test filter reads them masked.
  The agent reads `<secret:name>` for a value in a tool's description and its schema's `description`, `title` and `$comment`; keep secrets out of the rest of a tool definition.
- With a decision model and a text model, the executor offers `upload` on file inputs and on buttons and links
  that open a file chooser.
- **Safe targets and data:** test local or preview apps with synthetic
  data. Ask before a test or exploration touches production, uses a real
  account, spends money or messages people. Agent steps can send page
  text and screenshots to the configured model provider. Check reports,
  traces and videos for private data before sharing them.
- **Reuse existing code:** extend the existing tests, helpers, and page
  objects instead of duplicating setup or locators.
- **Agent instructions:** one goal per test, the wording on screen, real
  values in `Params`; judge meaning, not phrasing. Pass `Vision =
  VisionMode.On` when the answer is only in pixels. Name a test for what it
  covers, not for the verdict.
- **MCP sessions:** with no config, `open_session {engine: "@e2e-dev/web",
  app: {url}}` still works (topic `mcp`).
- **Output:** `.e2e/` is generated (`report.json`, `results/`, `cache/`): read
  it, never edit it. Commit `.e2e/cache/*.replay.yaml` to share replays.
- **Service options:** a service can be created with `autoStart: false`
  (`Define.DefineService(Start, null, null, false)`); it starts only for the
  targets that list its name in their `needs` (an object of service names in
  the config file), and only those targets see its value. A run starts only
  the services its targets with tests to run see or need; an `e2e mcp` session
  shares each service it needs with the other sessions and lists only the
  services it sees in its opening text.
- **Service environment:** a service reads the run's environment in
  `context.Env` (a fixture's `RunEnvironment`, or the process's when the run
  sets none). Runs in one process with different
  environments do not share a service: each starts its own.
- **Services that need services:** pass `needs` (a dictionary of the services,
  keyed by their config names, each the same object the config has) to
  `Define.DefineService`. They start first, even with `autoStart: false`, and
  stop after the service; its `start` reads their values with
  `context.Services.Get<T>(name)`. A service with `autoStart: false` also
  starts when a service that starts needs it. A key that is not the service's
  name, a value that is not the config's object, and a cycle are
  `INVALID_CONFIG` before any service starts. Independent services start in
  parallel and each waits only for its `needs`, so never rely on the order
  they were added; each `startupTimeout` counts from when its `needs` are
  ready. A failed start cancels the services still starting and stops the
  ready ones in reverse.
- **Server services:** `Define.Server(new ServerOptions { Executable = "node",
  ArgsFunction = (context, _) => ... })` is a service that spawns a process,
  waits for `ReadyPath` (default `/`), and yields a `ServerValue` (`Url`,
  `Port`). Without `Port` it takes a free one each run. Set `AutoStart = false`
  and name it in the target's `app.service` or `needs`, so it starts only for
  those targets; by default an app that can't start or crashes also stops the
  tests of other targets. A web target opens it
  with `"app": { "service": "frontend" }` in place of `url` (exactly one of the
  two): the run starts the
  service even with `autoStart: false`, and the replay cache and sessions key on
  `service:<name>`. Any service whose value has a string `url` works. In `e2e mcp` an exit
  after ready is a warning, and the next session starts it again.
- **A server that exits during a test run** (or a
  service that calls `Fail`) is not started again. The running test fails with
  `APP_UNREACHABLE`, and so does every later test on a target that depends on
  it. Fix the server (set its `Log`) and run again.
- **Uncaught errors in `e2e explore`:** an uncaught exception or unobserved task exception in the CLI's process, such as one an engine leaves, is `UNCAUGHT_ERROR`: the exploration stops, services shut down, and it exits 3.
- **Signals in `e2e explore` and `e2e doctor`:** the first Ctrl-C, `SIGTERM`, or closed terminal interrupts (exit 130), a second Ctrl-C or `SIGTERM` cuts the teardown of services short, and a third exits at once. A stopped run or exploration waits at most `cleanupTimeout` for an engine that is still preparing, then reports `CLEANUP_TIMEOUT` and releases what it prepares late. An interrupted `e2e explore` that had started prints `interrupted`, its run errors, and the summary. In `e2e explore`, teardown failures (a failed engine finish or service stop) are still `cleanup` run errors in `report.json`.
- **Failed navigations (web):** a navigation the browser fails (go to, reload,
  back, forward) is `ACTION_FAILED` with `navigation failed: ...`. When Firefox
  or WebKit fails to open the app, e2e asks the address: nothing answering is
  `APP_UNREACHABLE`, and an untrusted certificate is `ACTION_FAILED` ending in
  its code, such as `DEPTH_ZERO_SELF_SIGNED_CERT`. With `Connect` or a provider
  browser the address is not asked.
- **Unreachable apps:** when a navigation fails with `APP_UNREACHABLE`, the error message's hint says, for an app a service serves, to check that the service still serves it and to set `Log` on its `server()`; for a fixed `app.url`, to start the app there, point `app.url` at where it runs, or serve it from a `server()` service.
- **Run facts:** `report.json` names the checkout in `run.git` and the CI run
  in `run.ci` (`provider`, `runId`, `attempt`, `job`, `url`, `pullRequest`).
  A reporter's `RunStartedEvent` carries them, and each ordinary attempt emits
  `AttemptStartedEvent` and `AttemptFinishedEvent`. An `IArtifactStore` reads
  `StoredArtifact.File` (`Bytes` is deprecated) and has 5 minutes per call
  (topic `running`).

- **A hosted Expo device:** `ExpoSimulatorsOptions.SystemImage` is Android only: it picks the system image package the emulator boots (`system-images;android-36;google_apis;x86_64`), with or without `Device`, and is trimmed. A blank `SystemImage` fails the config load with `INVALID_CONFIG`, and a `SystemImage` on an iOS target fails the lease with `INVALID_CONFIG` before any session starts.
- **Device tools:** a call made inside an attempt takes that attempt's own open surface; otherwise the only open surface; it throws `INVALID_STATE` when several are open outside an attempt, or when several are open and the calling attempt has none (topic `mobile`).

## Choose test cases

Before writing tests, list the cases each requirement needs. Give each behavior
its own test and setup (topic `writing-tests`, "Cases").

- **Inputs:** try each allowed limit and the first value outside it. Where
  relevant, try empty, whitespace-only, zero, negative and fractional values.
- **Uniqueness:** try a duplicate of a record the test just created, even if
  the app also has seeded records.
- **Row actions:** repeat each action with each filter, search or sort active.
  Hide or move an earlier row, act on the second visible row and check which
  records changed. For filters, also cover groups where all, some or no rows
  match.
- **Totals:** use at least three counted items with different values and one
  excluded item. Check the exact result.
- **Rejections:** check the error and that the protected state stayed
  unchanged. In a separate test, retry with valid input immediately after
  rejection and verify success.
- **State changes:** test the reverse action from its own starting state.
  Reload to check persistence. After sign-out, revisit a protected page.
- **Fixed sets:** check the full set and exercise each member that has its own
  behavior.

Before finishing, match each planned case to an assertion that would fail if
the app broke that behavior.
