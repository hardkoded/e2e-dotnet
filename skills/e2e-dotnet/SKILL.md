---
name: e2e-dotnet
description: Writes, runs, and debugs end-to-end tests for web apps with the .NET port of e2e (NuGet packages E2E, E2E.NUnit, E2E.XUnit.V3, E2E.TUnit, E2E.Cli), which mixes Agent.ActAsync goals with exact locator assertions in Chromium. Also drives a project's running app live over the e2e MCP server to look at a screen, check a UI change, take a screenshot, and try a locator. Use when adding an E2E test, setting up e2e.config.json or a model provider, checking a change in the running app, or fixing a failing agent step, locator expectation, or replay-cache miss.
---

# e2e for .NET

An `E2ETest` opens the app in Chromium. `Agent.ActAsync` drives one goal with
a model; `Agent.AssertAsync`, `Agent.WaitForAsync`, and `Agent.ExtractAsync`
judge the screen. `Screen`, `App`, `Browser`, and `Expect` make exact
interactions and checks without a model. A verified agent step is recorded
and replayed on the next run with no model call; judgments still run live.

Text downloads are rescanned before reporting with all secrets known by then,
including later fills and JSON Unicode escapes of ASCII secrets.

## Start here: pick the reference for the job

Read the one reference that matches the request before doing anything else.
Each stands on its own; a reference names another topic only for a side
trip. The installed tool prints the same text with `e2e guide <topic>`
(`e2e guide` alone prints this page), and `e2e mcp` serves it as
`e2e://guide/<topic>`. Differences from the TypeScript
[tester-army/e2e](https://github.com/tester-army/e2e) are listed in
`COMPATIBILITY.md` in the e2e-dotnet repo.

| When you are | Topic | Read |
| --- | --- | --- |
| Adding e2e to a project, writing `e2e.config.json`, signing in to a model, picking a model provider, browser options, checking the setup with `e2e doctor` | `setup` | [references/setup.md](references/setup.md) |
| Looking at the running app, checking a UI change, taking a screenshot, trying a locator, filling a configured credential or secret with `type_secret`, or walking a flow while you write its test, over `e2e mcp` (actions take the node ids `observe` lists and report what changed on screen) | `mcp` | [references/mcp.md](references/mcp.md) |
| Writing or fixing a test: fixture members, locators, actions, matchers, sign-in, the `Browser` member (navigation, routes (`route.FetchAsync()` reads upstream before the handler decides; `BodyAsync()`, `BodyBytes`, and `DropHeaders` carry binary bodies and header drops), cookies with `CookiesAsync(url)` (only the cookies a request to the URL, or a list of them, would carry), `SetCookiesAsync` and `ClearCookiesAsync(new CookieFilter { ... })`, native dialogs, tabs with `Tabs()`, `WaitForPopupAsync(trigger)`, and `NewTabAsync()`, `Browser.Name` (a `BrowserName`: `Chromium`, `Firefox`, or `Webkit`; always `Chromium` over CDP) and `Browser.Version` as properties that fail with `INVALID_STATE` once the attempt ended, the page clock `Browser.Clock` (`InstallAsync`, `PauseAtAsync`, `ResumeAsync`, `RunForAsync`, `FastForwardAsync`, `SetFixedTimeAsync`, `SetSystemTimeAsync`: Playwright's `Page.Clock` for every tab; install and pause before `App.OpenAsync`, then `RunForAsync` fires the page's timers; only the page's time moves, the test's timeouts keep real time), downloads with `WaitForDownloadAsync` and `WaitForDownloadsAsync(trigger, count)` for several files from one trigger, CSS locators, iframes), `Locator.BlurAsync` (web only, `UNSUPPORTED_CAPABILITY` on a device), `Locator.SetInputFilesAsync` for a file input or an upload button that opens a file chooser, with paths or in-memory `FilePayload`s of under 50 MiB in all (an empty list clears the input; on the web a missing path, or one under a directory the runner cannot search, is `INVALID_ARGUMENT` before anything is clicked), and the pointer actions `SecondaryTapAsync`, `LongPressAsync`, `HoverAsync`, `DragToAsync`, `SwipeAsync` and tap `Modifiers`, `Count` (`new TapOptions { Count = 3 }`: 2 is `DoubleTapAsync()`, 3 or more needs the engine's `multiTap`, which the web and mobile engines have; mobile refuses more than 200; a `Count` above 1 does not combine with `Position`) and `Position` (an offset from the node's top-left corner, inside its border), the viewport points `Screen.TapAtAsync`, `Screen.DoubleTapAtAsync`, and `Screen.SwipeAsync(SwipePathOptions)` (a `ScreenPoint`: pixels or `"0%"` through `"100%"` of the viewport, `new ScreenPoint("50%", 120)`), `ToHaveRoleAsync(role)` (the role the tree shows; only the exact `img` reads as `image`), `ToBeInViewportAsync(ratio)` (waits for part of the match, or that share of its box, inside the viewport without scrolling; no match is outside, so `.Not` accepts zero matches; on a device `ratio > 0` is `UNSUPPORTED_CAPABILITY` once the node is on screen, as is any use on an engine without `ViewportIntersectionAsync`), the `SelectOption` forms of `SelectOptionAsync`, that `ClickAsync` and `DblClickAsync` record `locator.click` and `locator.dblclick` steps, and that `PressSequentiallyAsync` focuses the field then types through the engine keyboard (one call, or one per code point with `Delay`, all within one `Timeout`, `ACTION_FAILED` when a pause reaches it, `UNSUPPORTED_CAPABILITY` before any node resolves on an engine with no `Keyboard` or `focus`; a `Secret` goes through `FillAsync`) | `writing-tests` | [references/writing-tests.md](references/writing-tests.md) |
| Writing a test with NUnit: the `E2E.NUnit` base class, `[Test]`, `[Category("RealModel")]`, saved sessions (`[E2ESetup]`, `[E2ESession]`, `SaveSessionAsync`), `dotnet test --filter`, a complete test | `writing-tests-nunit` | [references/writing-tests-nunit.md](references/writing-tests-nunit.md) |
| Writing a test with TUnit: the `E2E.TUnit` base class, `[Test]`, `[Category("RealModel")]`, `[Retry]`, saved sessions (`[Test, E2ESetup]`, `[E2ESession]`, `SaveSessionAsync`), the run fixture, `dotnet test --treenode-filter` | `writing-tests-tunit` | [references/writing-tests-tunit.md](references/writing-tests-tunit.md) |
| Writing a test with xUnit v3: the `E2E.XUnit.V3` base class, `[Fact]`, `[Trait("TestCategory", "RealModel")]`, saved sessions (`[E2ESetup]`, `[E2ESession]`, `SaveSessionAsync`), `dotnet test --filter`, a complete test | `writing-tests-xunit` | [references/writing-tests-xunit.md](references/writing-tests-xunit.md) |
| Adding `Agent` steps, picking a model, budgets, the replay cache, custom executors (including `Executor.DecisionExecutor` from `E2E.Decision`, which acts through a decision model, set as `Model`, or a deprecated evaluation model, set as `EvaluationModel`; `GatewayDecisionProvider` serves the Vercel AI Gateway through the `Vercel.AI` package, and a failed Gateway decision call throws a `Vercel.AI.Gateway.GatewayError`; see the reference), `ExperimentalDecide.RunAsync` telemetry (`ITelemetry` integrations: a deprecated `OnEvaluate*Async` alias runs only when the integration lacks the current `OnDecide*Async` member, and `OnErrorAsync` gets the `ITelemetryRedactable.RedactForTelemetry()` copy of the error), the agent's `upload` tool (project-relative paths, never hidden files or files outside the project; `sample:` names one of six small sample files e2e ships), project tools added in code with `E2EConfig.WithTools` (`e2e mcp` serves them too; their `AgentToolContext.ObserveAsync` shows the whole screen there, and `ReadAsync` and `AttachScreenshotAsync` are refused with `POLICY_DENIED`) | `agent` | [references/agent.md](references/agent.md) |
| Running tests: `dotnet test` filters, the `e2e` tool (`e2e doctor` checks that `e2e explore` and `e2e mcp` can start; `--json` prints the `doctor-1` report for a host, `--check-model` calls each model once; `e2e cache ls|stats|clear` lists, sizes, or empties the replay cache), `report.json` for scripts, exit codes, CI, test filters (`Filter.DecisionFilter` from `E2E.Decision` runs only the tests a change can affect; NUnit, xUnit v3, and TUnit, mobile and Windows adapters included: `E2ERunFixture.Filters` and `ChangedSince`, or `E2E_CHANGED_SINCE`; `run.changes`, `run.filters`, and `filtered` skips in `report.json`), `--last-failed` reruns (`E2ERunFixture.LastFailed` or `E2E_LAST_FAILED=1`; `run.carried` in `report.json`, `FinishedRun.LastRun` for reporters, folded into the GitHub comment) | `running` | [references/running.md](references/running.md) |
| Handling a failed run: the trace page, `report.json` for scripts, `E2ESession.Report()` for a session you run yourself, error codes and their fixes, a visible browser, replay misses, phase timings, the agent step table, every model call | `debugging` | [references/debugging.md](references/debugging.md) |
| Exploring an app toward a goal without a test file, with `e2e explore` or `Explore.ExploreAsync` | `explore` | [references/explore.md](references/explore.md) |
| Driving a browser, a device, or a Mac app (`DesktopEngine`, `session.Fixtures.Desktop`) from plain code with no test framework (`Launch.LaunchAsync(engine, new LaunchOptions { App, Secrets, Headed, Timeout, ArtifactsDir, Cwd })`, `Host.NewSessionAsync`, `Host.Secret` (a host shares its `Secrets` with the sessions open beside it until it closes, and a session shares what it learned while a host is open; a host a test launches also redacts the `secrets` the run's config declares), `Session.SaveStateAsync`, `SessionState.ExportAsync`/`ImportAsync` with a 32-byte key you keep, and `CoreAgents.CreateAgent(session, CreateAgentOptions)` with `CachingActOptions.CacheKey` for an agent over a session; opened inside a test, a host's sessions are recorded in the test's report as `launch-1`, `launch-2` (`ReportStep.Actor`, `ArtifactRecord.Actor`) and closed with the test), or running isolated per-test sessions from your own runner: `E2EHost.OpenAsync`, `OpenHostOptions` (config value or file, target, `EngineFactory`), `host.OpenSessionAsync`, `E2ESession.CloseAsync` and the failures it returns (a hosted session has no test body: its first step that did not pass, `blocked` included, is the verdict, so `retain-on-failure` keeps its video; `E2EConfig.WithExecutor` sets the executor it runs), `Steps()` | `host` | [references/host.md](references/host.md) |
| Testing an iOS or Android app: `MobileEngine`, the `Device` fixture, picking a simulator (without `MobileOptions.Device`, `MobileEngine` skips booted devices another agent-device session holds, and `prepare` fails with `ENGINE_FAILURE` when every booted one is held, and with none booted agent-device boots a shut-down one: on iOS an iPhone over an iPad over an Apple TV, on Android a phone or tablet over a TV, then newest OS, then name order, and a reachable paired iPhone or iPad counts as booted; `prepare` logs a per-device timing line), video of the device screen, `Device.ViewportAsync()` (`ViewportSize(Width, Height)` in `Screen.TapAtAsync` coordinates), `Device.PressButtonAsync(HardwareButton)` (`VolumeUp`, `VolumeDown`, `Power`: all three on an Android phone or emulator, the volume buttons on a physical iPhone or iPad; `UNSUPPORTED_CAPABILITY` on an iOS simulator and an Android TV, `INVALID_ARGUMENT` for a value outside the enum; a step that counts as an action for the transition budget, not an agent tool; assert on the screen after it), `Device.PressRemoteAsync(RemoteKey)` (an Android TV or Apple TV remote button; `MobileTools.TvTools(engines)` is the agent's `tv_remote`), `Device.ShakeAsync()` (an iOS simulator or Android emulator; `UNSUPPORTED_CAPABILITY` on a physical device, a TV, or a provider's own backend), `Device.LockAsync()` and `Device.UnlockAsync()` (the screen lock, Android 11 or newer or an iOS simulator; `UnlockAsync` enters no PIN or passcode, and a lock that asks for one is `UNSUPPORTED_CAPABILITY`; unlock in `finally`, before `CloseAppAsync`), `Device.UninstallAppAsync` and `Device.IsAppInstalledAsync` (an app by bundle id, package, or listed name, the pinned app by default; each resolves to a `bool`; removing the build `InstallAppAsync` pinned unpins it), `Device.SetPermissionAsync` (the enums, or wire-name strings such as `"camera"` and `"grant"`; an unknown name or state is `INVALID_ARGUMENT` before any device command), `Device.UnstableRaw` (the test's agent-device session: name, device id and name, selection, and a raw `IDeviceClient` whose calls are not steps, replayed, or redacted, and that throws `NotSupportedException` for the `text-size` and `animations` settings, `apps.uninstall`, and `command.hardwareButton`; unstable; `INVALID_STATE` after the session is disposed; a custom agent tool gets the running attempt's from `MobileTools.UnstableDeviceSession(engines)`), a NativeScript `testID` or `accessibilityIdentifier` as the test id `GetByTestId` reads (an Android `accessibilityLabel` is put before the text), Limrun, BrowserStack, TestMu AI (`TestMuDevices`, `E2E.TestMu.Mobile`), and Revyl (`RevylDevices`, `E2E.Revyl.Mobile`, set as `MobileOptions.Provider`) hosted devices, a MAUI app through the DevFlow agent, known limits, `Locator.PressAsync("Enter")` tapping an unfocused field first, and the agent's `open_app` returning to the app under test when it names no app, a Compose Multiplatform field on iOS (for an empty (no value), editable, non-secure iOS field that reports no placeholder of its own, whose only child is a `StaticText` with no children, and whose label is a non-empty name, then `, `, then that child's text, that text is the field's `Placeholder`, the child is left out, and the name is the label before `, `; a non-empty `ContentDescription` stays the name, and that label is then the `Text`; any other field keeps its label and children), and `FillAsync` and `ClearAsync` refusing a node that is not an editable field with `UNSUPPORTED_CAPABILITY` (an iOS `other` that holds a value or only text is typed into), reading the field again before typing (a field the new capture no longer lists, an incomplete capture, or a changed input purpose or secure, disabled, or hidden state is a retryable `NODE_STALE` before anything is typed), looking at the screen again after the keyboard opens or closes (an unmoved control is acted on at once only when keyboard visibility is unchanged, else it waits out `TransitionMilliseconds`; a test's screen swipe waits out the remaining budget before it scrolls), and a `target_still_moving` refusal with `dispatched: no` being a retryable `NODE_STALE` | `mobile` | [references/mobile.md](references/mobile.md) |
| Testing a Windows desktop app: `WinAppEngine`, `WinAppTest`, the `Window` fixture, the `windows` target in `e2e explore` and `e2e mcp`, the interactive-desktop requirement, known limits | `windows` | [references/windows.md](references/windows.md) |
| Testing a native macOS app: `DesktopEngine`, `DesktopTest`, the `Desktop` fixture (`WindowsAsync`, `WaitForWindowAsync`, `WindowAsync`, `Keyboard.PressAsync`/`TypeAsync`, `CloseAppAsync`; a `DesktopWindow` handle has `TitleAsync`, `IsActiveAsync`, `IsClosedAsync`, `ActivateAsync`, `CloseAsync`), `DesktopOptions` (`Snapshot`, `PhysicalInput`, `Settle`, `MaxDepth`), the `macos` target in `e2e explore` and `e2e mcp`, the Accessibility and Screen Recording permissions, known limits | `macos` | [references/macos.md](references/macos.md) |
| Asked to bug bash or hunt for bugs: the bug-bash config, many `e2e explore` runs at once, proving each bug with a repro test | `bug-bash` | [references/bug-bash.md](references/bug-bash.md) |

References keep the rules and point to the docs for full API tables. A
pointer such as `Full reference: docs/reference/cli.mdx.` names a page of the
docs site: it is `docs-site/src/content/docs/reference/cli.mdx` in the
e2e-dotnet repo and online at https://www.hardkoded.com/e2e-dotnet/reference/cli/.
Pages under `docs/api/` are the generated API reference. Read the page only
when you need an option, matcher, or flag the reference does not show. A topic
printed alone by `e2e guide <topic>` or `e2e://guide/<topic>` never shows this
page, so each pointer stands on its own.

Two sibling skills install with `npx skills add hardkoded/e2e-dotnet --skill <name>`. `create-verification-skill` writes a project-local `verify-<app>` skill. `migrate-to-e2e` moves an existing Playwright .NET, Selenium .NET, Appium, Cypress, Detox, Maestro, or TesterArmy suite to e2e one slice at a time, with the old suite running beside the new one and a `MIGRATION.md` progress file. It reads the migration guide for the source runner first: the docs site's Migrate section (`https://www.hardkoded.com/e2e-dotnet/migrate/`) has `playwright`, `selenium`, `cypress`, `appium`, `detox`, `maestro`, and `testerarmy`. Hosted Limrun devices are covered in topic `mobile`.

Text downloads are redacted only when they are UTF-8 without NUL bytes; other files stay as served and `incomplete`; only a scan with an app secret labels a download `complete`, and a provider-key-only scan covers files up to 16 MiB and stays `incomplete`. `Browser.WaitForDownloadAsync` returns one file; `Browser.WaitForDownloadsAsync(trigger, count)` calls the trigger once and returns `count` files in start order, each its own artifact. See `writing-tests` for download handling.

## Scaffold with `e2e init`

`e2e init [directory]` writes `e2e.config.json`, a test project (a `.csproj` and
an `ExampleTests.cs`; or only the missing package references in an existing
`.csproj`), installs this skill, registers the `e2e mcp` server (in `.mcp.json`,
`.cursor/mcp.json`, and Codex's `.codex/config.toml`, which Codex loads in a
trusted project and a new session), and updates
`.gitignore`, skipping files that exist. `--engine web|mobile|desktop|none` picks the engine (`desktop` writes a `macos` target on Calculator and an example test; `--ci` writes no job for a `macos` target and says why). `--framework nunit|xunit|tunit` picks the
framework, `--install` runs `dotnet restore`, and `--example <name>` copies a
sample. In a
terminal it asks the questions no flag answered (engines, model gateway and
endpoint, skill locations, MCP locations), lists the changes, and asks to apply
them. It asks before replacing a symlinked skill directory with a copy or a link,
and declines by default. A rerun never touches an existing `e2e.config.json`,
but refreshes stale skill copies and updates the e2e entry of existing MCP
files. Leaving a question or declining the final plan writes nothing and exits
0; declining a symlink replacement skips only that replacement. You have no terminal, so pass `--yes`: it asks nothing and takes the default
of each question a flag (`--engine`, `--gateway`, `--endpoint`, `--framework`,
`--install`, `--skills`, `--mcp`, `--ci`) did not answer, and it never replaces a symlink. A run with no
terminal and no `--yes` exits 2. `setup` has the details.

## Quick start

A config with one web target and a model, and a test that drives one goal
and pins the outcome. `app.command` starts the app for you; leave it out to
start the app yourself before `dotnet test`:

```json
{
  "targets": [{
    "platform": "web",
    "app": {
      "url": "http://127.0.0.1:3000",
      "command": { "executable": "pnpm", "args": ["dev"], "log": ".e2e/logs/app.log" }
    }
  }],
  "agents": { "default": { "provider": "copilot", "model": "claude-sonnet-5.5" } }
}
```

Services are dependencies of the app (an email API, an OAuth provider, a database), defined in code:
`config.WithService(name, Define.DefineService(ctx => Start(ctx)))`, where `Start` is an async iterator that starts the
dependency, `yield return`s one object, and stops it after the yield (`finally`). They start in the order set, before the
app commands, and stop in reverse after them; the same holds in `e2e explore`, `e2e mcp` and `E2EHost.OpenAsync`. A test
reads the values with `Context.Services.Get<T>(name)`.
`config.WithCommandEnv(target, (services, ct) => ...)` makes `app.command.env` a function of them: it runs once (also when several targets share the function), after the
services start and before the app command, and `null` values drop. `SERVICE_START_FAILED`, `SERVICE_STOP_FAILED` and
`INVALID_SERVICE_VALUE` are the failures. Details: docs page `services`.

The first test (or `e2e explore`, or `e2e mcp` session) that needs the app
spawns `app.command` and polls `app.readyUrl` (default `app.url`) for a 200 to
499 status within `startupTimeout` (default 60 s); later ones find it running
and share it. It stops when the last of them lets go: a test's hold lasts until
the run fixture stops it (`E2ERunFixture`, topic `setup`; it also calls the
`reporters` of `e2e.config.json`), or until the test
process ends. Never ready is `APP_UNREACHABLE`, with
the output of `log` quoted: its first and last lines when it is long. A `url` answering before the spawn is
`APP_ALREADY_RUNNING` unless `reuseExisting` is `true` (CI ignores it). The
process gets only `PATH`, `HOME`, the temp variables, `SystemRoot` and
`COMSPEC`, `command.env`, and the host variables `inheritEnv` names. A `url` on port `0` (`http://127.0.0.1:0`, or
`[::1]:0`) takes a free port, which `{port}` carries into `args`, `env`, and
`readyUrl`; port `0` needs a `command`. `app.identity` and `app.environment`
(`test`, `staging`, `production`) key the replay cache beside the target; a
device target also takes `app.launchArguments` (a list of strings, or an object of argument name to string, number, boolean, or list of strings, set as `LaunchArgumentValues` in code; at most one of the two) and `app.permissions`, and `app.linkBase` (an absolute URL or a scheme such as `shopapp://`, no query or fragment), which `App.OpenAsync(path)` joins a path to and opens in the pinned app; an engine with no `EngineCapabilities.OpenLink` refuses it with `INVALID_CONFIG`; a web target takes `app.permissions` too (`grant` only, held by every page). `"permissions": "all"` (`AppConfig.AllPermissions`, upstream's `app.permissions: 'all'`) grants every permission the engine can, in place of the map: a web target grants each name its browser takes (an older Chrome's unknown name is left out), a device target makes one agent-device `all` grant before each fresh launch, and an engine whose `IEngine.GrantsAllPermissions` is false refuses it with `INVALID_CONFIG` at config load; the engine receives it as `EngineStartOptions.AllPermissions` and `EngineAppInfo.AllPermissions`. `WebEngine` refuses an undefined `BrowserName` and a `Viewport` or `Screencast.Size` side below 1 with `INVALID_CONFIG` when it is built. `IEngine.ValidateApp` (upstream's `validateApp`) checks a target's `app` at config load: `WebEngine` requires `app.url`, refuses device-app fields, and takes the permissions the browser grants; `MobileEngine` and `WinAppEngine` check their own app. Engines outside the assembly implement it with `EngineAppDeclaration` and `EngineAppCheckInfo`. The engine helpers (`KeyGrammar.ParseKey`, `ExpressionResolution.ResolveExpression`, `Urls.SameSite`, `Time.PollConditionAsync`, and the rest) are public for the same reason. Topic
`setup` has the full rules.

`targets` may list several entries, each with a unique `name` (default: its platform). A fixture names its target by overriding `E2EFixture.TargetName`, or a run names it with `E2E_TARGET=<name>` (upstream's `e2e run --target`, one name; `e2e init --ci` sets it in each pipeline job that runs one target); `E2EHost.OpenAsync` takes `Target`, `e2e mcp` takes `--target`, and `e2e explore` takes `--target` or the first target. A host or an MCP session with several targets and no name fails with `TARGET_REQUIRED`.

`App.BaseUrl` is `app.url` with the run's port and no trailing slash, so
`$"{App.BaseUrl}/api/users"` joins with one slash; it is `null` when the target
declares no `app.url`. `App.OpenAsync("settings")` still resolves against the
URL as declared: a base path that ends in `/` (`http://127.0.0.1:3000/app/`)
is kept, and one without it (`.../app`) is replaced, as any URL resolution
does. A `--config` path (`e2e explore`, `e2e mcp`, `open_session {config}`) is
absolute or relative to the working directory of that process; a missing file
is `CONFIG_NOT_FOUND`, naming the resolved path and, for a relative path, the
working directory it resolved against.
`open_session` ends with one line that names the first screen (revision, path, node count, "not listed") instead of listing it: `observe` lists the nodes, and action results report changes against that screen. It names the app URL, the port a free-port `url` was assigned, the
services the config declares (every session on that config file shares them), and the
app command (its executable, readiness URL, and `env` and `inheritEnv` names; no
`args`, no `env` values). The config reads the MCP server's environment, not
your shell's. `open_session {test}` opens with how the test ended: `HOOK_FAILED in beforeAll` (no steps, no screen) when a `[OneTimeSetUp]` failed, `TEST_TIMEOUT` when it ran out of time, the error of a task it left faulted and unobserved (`UNHANDLED_REJECTION` at `close_session` when that task faults after the body), and `Also failed:` lines for later failures (the `mcp` topic has the detail). A test marked as expected to fail with NUnit's property `E2E.Fail` (`[Property("E2E.Fail", "reason")]`, or set in the body) reads `failed as expected` with `Expected to fail: <reason>` when its body fails, and `UNEXPECTED_PASS` when it passes; `dotnet test` follows the mark too: a covered failure passes the test and a pass fails it with `UNEXPECTED_PASS`, with `expectedFailure` in `report.json`. The property on a fixture class marks every test in it (`[DescribeFail]` is upstream's `describe.fail`, the property with a reason its `fail` option on `describe`; the innermost reason wins, and a `[Serial]` fixture cannot be marked: `COLLECTION_ERROR`). A test can also mark itself with `Fail(condition, reason)` on `E2ETest` (upstream's `test.fail(condition, reason)`) in its body or a `[SetUp]`: the body runs on, a false condition marks nothing, a blank reason becomes `expected to fail`, and a call from a `[TearDown]`, an `[E2ESetup]` test, or a `[Serial]` member fails with `INVALID_ARGUMENT`. `Fixme(condition, reason)` on `E2ETest` (upstream's `test.fixme(condition, reason)`) skips the running test from its body or a `[SetUp]`, ending the method like `Assert.Ignore`: the report's skip has the cause `fixme` and the reason `fixme`, or `fixme: <reason>` for a reason that is not blank; a false condition skips nothing; a failure (a throwing `[TearDown]`, say) outranks the skip, and the attempt keeps the skip beside the failed status (cause `fixme` for `Fixme`, `explicit` for `Assert.Ignore`, whose reason NUnit lists beside the failure); a call from an `[E2ESetup]` test throws `INVALID_ARGUMENT`, and one outside a test throws `InvalidOperationException` where upstream collects a `COLLECTION_ERROR`. The xUnit v3 and TUnit `E2ETest` have `Fixme(condition, reason)` too, ending the test with their own skip. `SetTimeout(TimeSpan)` on `E2ETest` (upstream's `test.setTimeout`) changes the running test's timeout from its body or a `[SetUp]`, counted from the start of the attempt like the configured `timeout`; see the framework's `writing-tests-*` reference. `Step(title, body)` on `E2ETest` (upstream's `test.step`) runs `body` as one named step and returns what it returns: reports nest the calls made inside it under the title (`report.json` has a step of kind `step` with the api `test.step`, and each step inside it carries its index as `parent`); see the same reference.

```csharp
using E2E;
using E2E.NUnit;

public sealed class BillingTests : E2ETest
{
    [Test]
    public async Task Member_upgrades_to_Pro()
    {
        await App.OpenAsync("/settings/billing");

        await Agent.ActAsync("upgrade the workspace to the Pro plan");

        await Expect.That(Screen.GetByRole("status")).ToContainTextAsync("Pro");
    }
}
```

## Workflow: writing a test

1. Look at what exists: `e2e.config.json`, a test project that references
   `E2E.NUnit` or `E2E.XUnit.V3`. Nothing there: follow `setup`.
2. With a connected `e2e mcp` server (topic `mcp`), write the test while
   you walk the flow, not from memory after the walk. A test written
   afterwards fails on each name or step you got wrong, one run at a time.
   Before `open_session`, create the target's test class (`E2ETest` for web,
   `MobileAppTest` for iOS or Android, `WinAppTest` for Windows), opening on
   the screen it covers (step 3). Then add each step to the file as you take it in the
   session. An `ActAsync` goal goes in before you walk its path, and the
   path's actions stay out of the test. A `Screen` line is the `Test line:`
   its action printed, copied as is. When the outcome shows, `locate` it and
   add the `Expect.That`. The walk ends with the test written. Without a
   server, learn the accessible names the app renders from the components or
   a run with `E2E_HEADLESS=0`.
3. List the cases, then shape the class before the steps (topic `writing-tests`, "Structure", "Cases", and "Review"):
   one test class per feature, and in it one test method per behavior,
   named for the outcome it verifies. Each test runs arrange, act, assert,
   in that order: reach the starting state, do the one thing under test,
   then every `Expect.That` or `Agent.AssertAsync` at the end. A second
   outcome worth checking is a second test, so a failing name says what
   broke. A step is an `Agent.ActAsync` goal or `Screen` lines. When
   `e2e.config.json` configures a model, or code sets a model or an executor
   (`AgentOptions.Executor`, `E2EConfig.WithExecutor`; the JSON file cannot
   hold an executor), on the default agent (or a named agent under `agents`), write user flows (forms, buttons,
   cart and CRUD mutations, navigation, sign-in) with `Agent.ActAsync`,
   values in `Params`; reuse the existing helpers and page objects, and do
   not avoid `ActAsync` on a new user flow merely because an `[E2ESetup]`
   test or a sign-in helper uses `Screen` actions. Never assert mid-way
   (use `WaitForAsync()` on a narrowed locator), name repeated locators and
   values (a `const`), and own server data and its cleanup in the
   framework's setup and teardown (`try`/`finally`). Start it on the
   screen it covers, since every rerun pays for the steps
   before: in a browser a sign-in through the app's API in the test's setup
   (cookies set with `Browser.SetCookiesAsync`; a `Secret` cannot go into a
   request body, so that setup reads its own test account) instead of the sign-in form, and
   `App.OpenAsync` on that screen's path; on a device `Device.OpenLinkAsync`;
   and data from the app's API (topic `writing-tests`). Exact values go
   through `Screen`.
4. Audit every test before running it:
   - **Prefer `Agent.ActAsync` when an agent is configured:** normal UI flows
     (submitting forms, editing or deleting items, navigating, signing out)
     use `ActAsync` with `Params` and end with a verifying matcher or
     `Agent.AssertAsync`, which confirms it for the replay cache. Reserve
     `Screen` actions for low-level mechanics (a keyboard shortcut, a drag
     offset, an empty submit), a sign-in setup test, or a config with no
     model.
   - **One behavior per test, no undone actions or unchecked screens:**
     split a test whose name joins two behaviors with "and". Never undo an
     action before asserting its effect (an end state equal to the start
     hides a no-op), and never navigate past a screen before checking what
     the test promised on it.
   - **Second item shown, never the first:** in every test that removes,
     edits, or toggles one item of a list, arrange adds two items (`A`,
     then `B`), act targets the second item shown (`B` in append order, `A`
     in newest-first order, never the first), and assert checks the first
     item is unchanged. Bad: add `A`, add `B`, delete `A`. Good: add `A`,
     add `B`, delete `B`, assert `B` is gone and `A` is unchanged.
   - **No mid-test assertions:** every `Expect.That` and `Agent.AssertAsync`
     sits at the end of its test with no action after it.
   - **Every test runs alone:** no test depends on an earlier test's state;
     any test must pass alone by its filter, twice in a row.
5. Run only the test you are working on:
   `dotnet test --filter "FullyQualifiedName~<Class>.<Method>"`, with the
   settings in "Rerunning a test while you fix it" below. Agent steps need a
   model in the config and that provider's authentication. Tests without
   agent steps need no model. A model request is sent again, up to 5 times,
   after a network failure or a 408, 409, 429, or 5xx answer (waiting the
   provider's `retry-after` when it asks for under a minute, otherwise 2 s
   doubled each time), and only then fails with `MODEL_PROVIDER_FAILED`.
   Bedrock signs with the `AWS_ACCESS_KEY_ID` and `AWS_SECRET_ACCESS_KEY` variables or, with none set, the AWS credential chain (shared profile, SSO, container and instance roles). A SigV4-signed Bedrock request (AWS credentials, not a Bedrock API key) is signed again for every attempt, so a long wait does
   not end in `RequestExpired`.
6. When it fails, fix it from what the run recorded (next section).

## Workflow: fixing a failed test

The run already saw every screen up to the failure. Fix from what it
recorded; never walk the flow again from the start over MCP just to see a
screen.

1. Read the exception's `Code`, message, and `Details` (what was expected and
   observed, what the locator asked for, how long it waited). Then read the
   failed attempt's trace page, `.e2e/results/<result>/trace.md`: every step
   with what it did, what the app logged, the agent's turns, and
   `## Screen at failure`, the screen one node per line, with the nodes
   closest to what a failed locator asked for (topic `debugging`).
   An agent step's events tell each look at the screen (`observation`: the nodes
   read and its bytes, `Observation.Revision`, `b1`, `b2`, ...) and each action
   (`engine`: `tap`, `type`, `tool:<name>`); `report.json` keeps the last revision
   as `observationRevision` and the largest read as `metrics.observationBytes`.
   A failed attempt that also carried a skip says `Also skipped: <reason>`.
2. Fix every line that evidence covers, not only the one that failed: the
   screen at failure shows the names the rest of that screen's lines need.
   Fix the locator, the expectation, or the app. Never add a sleep.
3. A test stops at its first failed step (`Expect.Soft` lets it go on, and `Expect.That(value, "what it checks")` checks a plain value, as upstream's `expect(value)`), and
   every wrong line after it costs another run. Before rerunning, check the
   lines after it as far as you can: against the screen at failure, the app
   source, or a live session.
4. For a screen the evidence and the source leave out, look live (topic
   `mcp`): open or reuse a session (keep it open across runs while you write
   or fix a web test), go straight to that screen, then
   `observe` and `locate`. On the web, `navigate` to the path of the URL
   under `## Screen at failure` or the screen's route, and tap only to reach
   a state no URL opens. `e2e mcp` opens a device session on a local
   simulator or emulator, or on a hosted device with
   `E2E_MOBILE_PROVIDER=limrun` or `devflow`, and launches the pinned app
   fresh before the first observation (`devflow` attaches to the running
   app). It installs no build, so the target needs `app.bundleId`. A hosted
   device bills until the session closes, so close it when done. With no
   config, `open_session {engine}` takes a web engine's `options.browser` as a
   factory call of a hosted browser, `{package: "@e2e-dev/kernel"}` or
   `{package: "@e2e-dev/testmu"}`, or `{package: "@e2e-dev/revyl/web", options:
   {app, url}}`, each with its `options`; anything else is `INVALID_ARGUMENT`. Only one
   session can drive a device target at a time. A `windows` target launches the
   executable `app.appPath` names (or attaches to the app `app.bundleId`
   names) before the first observation, on Windows only, and needs an
   unlocked desktop for keys and clicks (topic `windows`).
5. Rerun only that test, the way the next section says (topic `mcp` says
   when a session must close first). Repeat with the next failure.

## Rerunning a test while you fix it

Every run of a failing test waits out its failure, and every `Agent.ActAsync`
that runs live spends model calls. Keep each rerun to the one test and the
lines you changed:

- Filter by class and method, not the project or the suite:
  `--filter "FullyQualifiedName~<Class>.<Method>"`. A filter that matches no
  test runs nothing, so check the name after you rename a class or method.
- Set `"actionTimeout": 5000` in the config (or `ActionTimeout` on the
  fixture) while you iterate: a locator that matches nothing fails in 5 s
  instead of the default 30 s. It also bounds each action inside an agent
  step, so keep it longer than the slowest screen takes to load. A call's own
  timeout still wins. An `Expect` already gives up after 5 s by default
  (`assertionTimeout`).
- A call's `Timeout` of `TimeSpan.Zero` sets no deadline of its own: the call
  waits until the test timeout instead of failing at once. It works on locator
  actions, `WaitForAsync`, `Expect` matchers, `ToHaveScreenshotAsync`,
  `Browser.GotoAsync`, `WaitForResponseAsync`, `WaitForRequestAsync`, `WaitForPopupAsync`, and `WaitForDownloadAsync`. A
  negative `TimeSpan` fails with `INVALID_ARGUMENT` (`INVALID_CONFIG` from `Expect.Poll` and `ToPassAsync`, which also refuse a bad `Intervals` list, and a deprecated `Interval` that is zero or negative or set beside `Intervals`). `Expect.Poll` and
  `Expect.That(block).ToPassAsync()` with a zero
  `Timeout` retry until the cancellation token you pass ends. `Agent` calls take a positive
  `Timeout` only: zero or less is `INVALID_ARGUMENT`.
- Keep the replay cache on. A failed run keeps the recording of every goal
  a later check or wait confirmed (the wait closing the arrange block, topic
  `writing-tests`), and the next run replays those with no model call. New,
  changed, and failed goals run live, and so does a replay the trace page
  shows as handed off. A handed-off goal's first prompt lists the replayed
  actions, says `Replay stopped (<reason>) after N of M recorded actions.`, and
  tells the agent to continue from the current screen without redoing them;
  an `end-mismatch` adds a warning to check the step took effect, and an
  action that failed with an unknown commit state adds a warning to verify the
  current state first. A replay that stops before it performs any action, for
  whatever reason (`action-failed` and `action-uncertain` included), is a
  miss, not a hand-off: outside `cache.strict` the goal runs live from the top
  with no notice, and under `cache.strict` it fails with `REPLAY_STALE`
  (except for `gap`). A `truncated` recording never replays, and no later run
  ends that miss, so the list reporter ends the step's line with
  `not replayed: truncated` on every run until the step changes; the `End`
  progress (`StepProgress.Cache`, a `StepProgressCache` with `Mode` and
  `Reason`) carries the cache's part for `OnStep` and custom reporters, and the message says how to re-record: a `read-write` run with
  `cache.strict` set to false, then commit the changed entry under the cache directory. A `gap` is an action the cache can't repeat: a mutating
  project tool, or a value the agent read off the screen, typed after it saw a
  screenshot, or worked out from the date (the recording's `derived` field,
  and `Cache.Derived` of a step whose replay stopped there, name the rule: `whole-node`, `minted-token` (also any value typed into an `autocomplete="one-time-code"` field, or into the focused field in a step that showed one, where only a whole value of two or more characters that the instruction or `params` spell out replays), `date`, or `pixels`). Values
  from the instruction or `Params`, and values the agent composed itself,
  replay, so put stable values in `Params`. Values typed in a row into several fields, with only taps or `Tab` between them, are also judged joined: a code the page showed, typed one digit per box or three and three, makes the recording a gap from its first piece, even when no field declares a purpose. `AssertAsync`, `WaitForAsync`,
  and `ExtractAsync` always call the model. Leave `cache.mode` at `read-write` rather than
  `off`: `off` sends every goal to the model again. To run once against the live
  agent (a new model, or the one live run after a test passes), set
  `E2E_NO_CACHE=1` for that run: it turns the cache `off` over the config, in CI
  too, and records nothing. Each step still runs and calls the model instead of
  replaying cached actions. `E2E_CACHE_DIR_OVERRIDE=<dir>` is upstream's `--cache-dir` for
  that run (over `E2E_CACHE_DIR` and `cache.dir`). Only a `read-write` cache
  records: the local default, but not with `CI` set and no cache mode in the
  config, nor under `cache.strict`. A cache of your own is an `IStepCache` set with
  `E2EConfig.WithCacheStore`: it has `Writable` (false when it never writes or deletes),
  `Read`, `Delete`, and `Write`, which returns the bytes it wrote, or `null` when it
  did not write (the step then reports `NotWritten`, not `Saved`). A stopped run (Ctrl-C, a command your
  tool's timeout kills) saves nothing, so give the command a timeout longer
  than the test. A replay's end check skips text that reads differently on
  every run (an id, a duration, a date, an ISO 8601 instant, a clock time)
  while a stable change exists on either side of the step's delta (something
  appeared or disappeared), and reads it in an alert as one placeholder,
  so `Saved at 2026-10-24T15:41:27.955Z` and `Saved at 2026-10-24T15:30:00Z`
  are the same alert. A count that names what it counts (`3 records imported`, `42件`)
  is dropped only from a side that has a stable change of its own, so it stays
  even when the opposite side has one. A run summary would count the cache by step in a
  `Cache  4 replayed · 1 handed off · 1 missed · 1 not saved` row (not saved: steps of
  passing and flaky tests whose cache write is `Unconfirmed`, `NoChange`, or
  `NotWritten` in the attempt that passed); the port's internal
  `ListReporter` renders it, but only `e2e explore` prints a run summary (#799),
  so a test run does not show it. Read `ActResult.Cache` for a step instead.
  The same renderer quotes the app's first 3 errors in a failed test's block,
  under its `app N errors logged` row; that is not shown today either. On a
  terminal it also paints a live window (the running files and tests with a
  ticking clock, each agent step's model turns and tool calls, and the
  summary), and it prints a test's console output (`OutputEvent`) above it;
  nothing shows these today, and nothing emits `OutputEvent`.
  A `navigate` to a full URL on the app records as its path, query, and
  fragment and replays on the origin the app runs on then, so a recording
  follows the app to another port or host; re-record older entries to pick
  this up.
- Don't rename the test or its class, and don't reword a goal, change its
  params, or change the agent's `context` once a goal passes. Each is part of
  a recording's key, so every goal it touches records again live. Fixing a
  locator or an expectation keeps the recordings.
- `AssertAsync` and `WaitForAsync` take `Params` like `ActAsync`, so
  `AssertAsync("the table shows company {name}", new AssertOptions { Params = ... })`
  checks the value the act typed. The judge sees a `Secret` by name only: check
  a secret's value on screen with a locator assertion (topic `agent`).
- A run-unique value in `Params` (a timestamped name, a fresh email) goes in as
  `Values.Unique(...)`, so the recording does not change with the value. The
  substitution also covers the value as a URL spells it (`Ada%20Lovelace` in
  a path, `Ada+Lovelace` in a query), as the slug an app derives for a record
  path (`ada-lovelace`), and a multi-line value as the screen shows it, on
  one line. A short value is never matched inside the slot written for a longer one. A recording with a `{{param:...}}` placeholder the call cannot fill is a miss (`invalid-entry`), and a `Values.Unique` value cannot contain `{{param:` (topic `agent`). The value may sit at any depth of `Params`, and the slot also stands for it in a target's name, in an upload path and in an end anchor (a status reading `Saved E2E-abc` is recorded as its slot and checked with this run's value). A step whose text spells `{{param:` is not recorded.
- Take `[Retry]` off the test while you iterate (NUnit only; xUnit v3 has no
  retry). The first attempt replays; outside `cache.strict`, each retry runs
  every goal live and waits out the failure again.
- Once the test passes, put `actionTimeout` back and run it one time with
  `"cache": { "mode": "off" }`: every goal runs live at the config's
  timeouts, which shows the agent still reaches it without its recordings.
  Then set the mode back.

## Rules

- Text matches are exact by default. A locator that matches two nodes
  fails with `LOCATOR_AMBIGUOUS`; narrow it, or add `First()` to an `a.Or(b)`
  whose branches both match (topic `writing-tests`). When a filtered locator
  matches nothing or too many, the message lists the candidates each filter
  step left, counted after the failure; the step where the count jumps or
  drops to 0 is the one to change.
- On the web, queries are Playwright's, run on the page: a plain query does
  not enter an iframe (use `Browser.FrameLocator(css)`; the agent's tree leaves out a frame from another site, so reach it with that and pixels), `GetByRole("textbox")`
  finds a `contenteditable` host only with `role="textbox"` on it (otherwise
  use `GetByLabel` or `GetByTestId`), and a `Regex` is a JavaScript regular
  expression tested against the raw text (topic `writing-tests`).
- On the web the observation reads an empty painted rectangle (no children, no text, no role, a background, border, or
  outline, at least 12 CSS pixels on each side: a canvas node, a drop zone, a swatch) as role `box`. It is for the agent and
  for `GetByTestId`; `GetByRole` has no `box`.
- Narrow a locator with `Filter(hasText:, hasNotText:, has:, hasNot:)`; any
  of the four, at least one. `hasText` and `hasNotText` are case-insensitive
  substrings (or a `Regex`) over the subtree text. `has` keeps, and `hasNot`
  drops, a match whose subtree resolves the inner locator. `Filter()` with
  none is `INVALID_LOCATOR` (topic `writing-tests`).
- Actions wait for readiness and `Expect` retries. Reads such as
  `TextContentAsync` wait for one match until the action timeout, then answer
  the current value; `CountAsync` and `IsVisibleAsync` answer from the current
  screen. Nothing waits for a value to change, so use a matcher when a value
  has to settle.
- A callback the test hands the app that no step awaits, a `Browser.RouteAsync`
  handler or an `OnDialogAsync` handler, fails the next step with its error.
  When no step follows, the test fails with it at its end, within the cleanup
  timeout (`E2ESession.SettleAttemptAsync`, run by the `E2ETest` base classes
  after the body and again after the teardown); a handler still running then
  fails with `CLEANUP_TIMEOUT`. An engine reports such a failure from
  `IEngineSession.SettleAttemptAsync`, once (topic `writing-tests`).
- An engine that acts differently for a test's step than for the agent (a
  device that settles only for the agent) overrides the `IEngineSession`
  overloads that take an `OperationContext`: `PerformAsync`, `PerformAtAsync`,
  `SwipeAsync`, and `BackAsync`. Every other session call also takes one
  (`OpenAsync`, `ObserveAsync`, `PressAsync`, `TypeTextAsync`, `LocateAsync`,
  the screenshot, video, and state members, and the rest), and the runtime
  passes it. `context.Origin` is `OperationOrigin.Test` for a step of the test
  and `OperationOrigin.Agent` for the agent. The overloads without a context
  stay, and an engine that overrides only those acts the same for both. The context also carries `RunId` and `AttemptId` (the ids
  `EngineStartOptions.RunId` and `AttemptId` named at start); `OperationContext.Test`
  and `Agent` themselves hold none. For a test's step on `PerformAsync` and
  `PerformAtAsync`, `OperationContext.Timeout` is the time left of the action's
  deadline (a call's `Timeout` option, else the action timeout), at least 1 ms;
  `WebEngine` uses it as the action's timeout. It is null for the agent and for
  a context built by hand: the engine then keeps its own action timeout.
  `SwipeAsync`, `BackAsync`, and `ResizeAsync` carry the agent's remaining step
  budget, and the app's open, back, restart, clear-state, and screenshot calls
  carry the browser budget, so `context.Timeout` is the time the call has. The
  agent's perform calls carry the step's remaining budget as well, and so does a
  replayed recorded action.
- An engine with run-owned resources, such as a hosted device, implements
  `IPreparableEngine`: `PrepareAsync` runs once per engine before its first
  worker, and `FinishAsync` when the run ends. The run fixtures and
  `Runner.RunAsync` call both; a standalone host calls them around its
  attempt. An engine that keeps a worker's resources for a replacement
  implements `IDisposableEngine`: its `DisposeAsync(EngineDisposeContext)`
  leaves them while `ReuseSignal` (a live `CancellationToken`) is not
  canceled. No scheduler in the port grants that signal.
- An engine that can save and reuse the app's state overrides
  `IEngineSession.CaptureStateAsync` and `RestoreStateAsync` (an `EngineState`:
  a format, a version, opaque data). Without them they fail with
  `UNSUPPORTED_CAPABILITY`. Each call is bounded by the action timeout
  (`OPERATION_TIMEOUT`). `WebEngine` implements both (cookies, local
  storage, IndexedDB) and declares `EngineCapabilities.State`, which the report
  records as `stateCapability`. With NUnit, xUnit v3, or TUnit, `[E2ESetup]` and
  `[E2ESession]` call them (topics `writing-tests-nunit`, `writing-tests-xunit`, and `writing-tests-tunit`).
- To reach a node below the fold, `Screen.ScrollUntilVisibleAsync(locator,
  new ScrollUntilVisibleOptions { Direction, Momentum, Timeout })` scrolls the viewport
  (`ScrollDirection.Down`, `Momentum.Slow` by default) until the locator resolves
  visibly. On a device, a node whose centre the soft keyboard covers is hidden, so the
  scroll goes on past it and `ToBeVisibleAsync` fails on it. The keyboard's own keys and dock, the focused field, and a container with a child still showing stay visible (topic `mobile`). A tap
  agent-device refuses because the keyboard or an overlay covers the target fails
  `ACTION_FAILED` with a message that names the cover. On a locator
  (`list.ScrollUntilVisibleAsync(row)`) each step swipes that node,
  so a feed or table that is its own scroll container pages. `Timeout` is its own
  default of 30 s, not `actionTimeout`, and bounds the whole scroll, each swipe
  included. `Momentum` is the stride of each step: a longer one must not carry the
  target past the surface unseen, as a virtualized list does. It fails with
  `LOCATOR_NOT_FOUND` when the deadline expires first (a swipe it cut short
  included) and `INVALID_LOCATOR` for a target made by another screen (topic
  `writing-tests`).
- To reach the end of a page or a list, `Screen.ScrollToAsync(ScrollEdge.Bottom)` scrolls it to an
  edge (`Top`, `Bottom`, `Left`, `Right`) as far as it goes, and `Locator.ScrollToAsync(edge)` scrolls that node or
  its nearest ancestor that scrolls along the axis. `ActionOptions.Timeout` bounds the whole scroll. On the web
  the screen scrolls the page, else the pane under the viewport's center, with the page's own scroll API (no
  wheel event, `scroll-behavior: smooth` skipped), and follows content that grows at the end. On a device it
  drags from the middle of the node's box (the screen on `Screen`; locate the list, not a row), up to three drags
  between reads, until a drag moves nothing; a spinner does not count as movement, and a list with
  pull-to-refresh refreshes on `Top`. It fails `ACTION_FAILED` (`scrollTo('bottom') did not reach the edge within
  30000ms (...)`) when the timeout comes first, `INVALID_ARGUMENT` for an unknown edge or a frame's screen
  (call it on a locator inside the frame), and `UNSUPPORTED_CAPABILITY` on the Windows engine, which does not
  declare the `scrollTo` action. To reach a row a feed loads, use `ScrollUntilVisibleAsync` (topic `writing-tests`).
- On the web, a swipe is a wheel gesture, as a person scrolls: the viewport swipe wheels by a share of the
  viewport, and a node swipe moves the pointer over the node and wheels by a share of its box. A node that
  nothing scrollable holds scrolls nothing. `Expect.Soft(screen)` keeps a screenshot failure like `Expect.Soft(locator)`.
- A `Browser` call, an `App` call, and a device fixture call report an engine failure the same way, and a timeout names the call:
  `operation timed out in browser.goto <url>`, `... in browser.waitForResponse "foo.css"`, or `... in app.open /orders`. A browser call on
  an engine that has no browser, including `OnDialogAsync` and the download waits, is a `ConfigurationException`.
- A locator reports an engine failure in the test's own codes, with the engine's
  error as `InnerException`: `NOT_ACTIONABLE`, `ACTION_MAY_HAVE_COMMITTED`, and
  `OPERATION_TIMEOUT` are `ACTION_FAILED` (the timeout reads `operation timed
  out: <locator>`), a stale node or a missing frame is `LOCATOR_NOT_FOUND`, an ambiguous
  frame is `LOCATOR_AMBIGUOUS`, and `INVALID_STATE` is `APP_NOT_OPEN`. Match on
  `ACTION_FAILED`, and read `InnerException` for the engine code. `CANCELLED`
  and `ENGINE_FAILURE` keep their codes, and `UNSUPPORTED_CAPABILITY` is a
  `ConfigurationException`. A caller's cancel on a web session is an
  `EngineException` `CANCELLED`; on a persistent session (`cdpEndpoint`) it stays
  an `OperationCanceledException`, because it waits on a reconnect that the cancel
  also ends. Catch both. A `locator.WaitForAsync` that runs out fails with
  `LOCATOR_NOT_FOUND` (`locator did not become <state>: <locator>`), not `TIMEOUT`, and a pass verifies the
  acts before it. A stale node found by an action is looked up again
  within the action timeout before the action fails.
- A read or navigation that times out fails with `OPERATION_TIMEOUT` and is not
  retried, even when the call log mentions a detached element or a navigation
  race. On a device, an input (tap, fill, key, swipe, `Back`) the device does not
  answer within `actionTimeout` fails with `ACTION_MAY_HAVE_COMMITTED` and is
  never repeated; one the timeout ran out before is not sent and fails with
  `OPERATION_TIMEOUT`; a long press that holds at least as long as the time left
  is refused with `NOT_ACTIONABLE`. A locate, an observation, or a screenshot
  on a device (a locator, `Expect`, `ToHaveScreenshotAsync`, `Screen.TreeAsync`)
  runs within the timeout of the call that takes it, and its snapshot and its
  capture or viewport probe share that one operation budget (a call with no
  timeout gets `actionTimeout`). A device that stops answering fails the step
  with `ACTION_FAILED` (`InnerException` `OPERATION_TIMEOUT`) instead of holding
  it until the test timeout. `WaitForAsync`, `Expect`, and `ToHaveScreenshotAsync` give their
  last read extra time, up to their slowest read so far and within the test
  timeout, so a screen that shows up during it still passes. An engine session
  takes the screen's pixels with the tree through
  `ObserveAsync(new ObserveOptions { Pixels = true, Comparable = ... }, timeout, ct)`
  (`Observation.Pixels`, secure fields covered); the screenshot shares the
  observation's budget, and a device that stops answering fails the call with
  `OPERATION_TIMEOUT`. Any other failure of the screenshot leaves the
  observation with the tree alone.
- Secrets never appear in test code. Declare them under `secrets` in the
  config and read them with `Secrets.Get(name)`; accounts come from
  `Credentials.User(name)`. Hand the `Secret` only to `FillAsync` or
  `ActOptions.Params`. The config also takes `credentials`
  (`{ "admin": { "username": "...", "password": "..." } }`): the password is
  the secret `admin.password`, `E2E_USER_ADMIN_USERNAME` and
  `E2E_USER_ADMIN_PASSWORD` win over the config and may replace either field,
  and the runner redacts it. While a test runs, `Credentials.User(name)`
  returns the account the config declares (a name the config does not
  declare reads the `E2E_USER_*` variables alone), and `e2e explore` carries
  every configured account into its steps. A secret or a credential's
  password may be a provider the code sets, `config.WithSecretProvider(name,
  ct => ...)` or `config.WithCredential(name, username, ct => ...)` (a
  `SecretProvider`, a `Task<string>`): the runner asks it on every fill, and a
  value under 6 code points fails the fill with `SECRET_UNAVAILABLE` (a
  credential's password: `AUTH_CREDENTIAL_UNAVAILABLE`). The `E2E_SECRET_*`
  and `E2E_USER_*` variables still win over it.
- An engine built in code (upstream's `targets: [{ engine: ... }]`) is set with
  `config.WithTarget(name, engine)` (an `IEngine`; the target keeps the app of
  the target of that name, and its platform is the engine's) or
  `TargetConfig.Engine`. An `EngineHandle` (`EngineManifest.DefineEngine(...)` or `ProtocolClient.ConnectEngine(...)`) is a target too: `config.WithTarget(name, handle)` or `TargetConfig.EngineHandle`. Config load serves an in-process handle through `ProtocolClient.ProtocolEngine` (a connected one stays as declared), checks the app against what it declares (`LaunchArgumentValues`, `GrantsAllPermissions`, `FileApps`, `Session.OpenLink`, `ValidateApp`), and the digest reads it. The runner does not drive a handle yet: `E2EFixture`, `E2EHost.OpenAsync`, explore, and mcp refuse it with `INVALID_CONFIG`. `E2EFixture`'s default `CreateEngine`, `E2EHost.OpenAsync`, `e2e explore`, and `e2e mcp` run an `IEngine` target; the `MobileAppTest` and `WinAppTest` fixtures build their own. A run
  checks every secret the engine's options hold (`IEngine.Secrets`) against
  `config.secrets` at load, naming the nearest secret for a typo and never
  accepting a credential's password, and the engine's name, version, platform,
  and capabilities enter the config digest.
- An engine written as a set of functions (upstream's `defineEngine`) is
  `EngineManifest.DefineEngine(EngineSpec)`: it checks the spec when it is built
  (`SpiVersion` must be `1`, `Version` is required, a declared member needs the
  members it depends on, and the fixture names are lower-camel and not `agent`, `app`,
  `screen`, `platform`, `request`, `services`, or `session`) and returns an
  `EngineHandle` with the computed `Capabilities`. `EngineSessions.CreateEngineSession`
  (upstream's `createEngineSession`) wraps a handle as an `ITargetSession`: it
  mints the refs' revisions, routes each verb to the member that implements it,
  and refuses an action kind the engine did not declare. It sits beside `IEngine`;
  the test runner and the agent still take an `IEngine`. `ProtocolServer.ServeEngineAsync(handle)`
  (upstream's `serveEngine`) serves a handle over the engine protocol on stdin and
  stdout, and `SpawnTransport`, `SocketTransport` and `LoopbackTransport` open the
  streams a client speaks over. `ProtocolClient.ConnectEngine(new ConnectEngineOptions { Manifest, Transport })`
  (upstream's `connectEngine`) turns a server into an `EngineHandle`, and
  `ProtocolClient.ProtocolEngine(handle)` (`protocolEngine`) serves an in-process
  handle through `LoopbackTransport`; the harness still takes an `IEngine`. `EngineSpec.StartAttempt`
  takes an `EngineAttemptContext` and `EngineSpec.Dispose` an `EngineDisposeContext`. `EngineSpec.ReadStyle`
  (upstream's `readStyle`) adds the `computed-style` capability, which needs `Observe`:
  an engine reads allow-listed rendered properties of an observed node
  (`ComputedStyles.ComputedStyleProperties`) for a read-only project tool's
  `AgentToolContext.ReadAsync` (topic `agent`).
  `EngineSpec.ViewportIntersection` (upstream's `viewportIntersection`) adds the
  `viewport-intersection` capability, which needs `Locate`: it measures how much of
  a located node is inside the viewport as a `ViewportIntersection`, which
  `ToBeInViewportAsync` calls (an `IEngine` declares `EngineCapabilities.ViewportIntersection`
  and implements `MeasuresViewport` and `ViewportIntersectionAsync`). `EngineSpec` also
  declares `SelectsDevice` (needs `Prepare`), `GrantsAllPermissions`,
  `LaunchArgumentValues`, `FileApps`, and `Isolation` (`EngineIsolation.Attempt`, the
  default, or `EngineIsolation.Worker`). The manifest carries them; config validation reads `FileApps`,
  `LaunchArgumentValues`, and `GrantsAllPermissions`, and the runner reads only `FileApps`. `IEngine.FileApps` lets a target's `app.url` be a
  `file:` URL (one file on this machine, no host, never a directory): an engine without
  it gets `INVALID_CONFIG`, and `EngineAppCheckInfo.FileApp` tells `ValidateApp`.
  `WebEngine` declares it and refuses a file app with `Browser`, `Connect`, `Headers`,
  or `BasicAuth`. Navigation takes a `file:` URL only for a file in the app file's
  directory or below it (symbolic links resolved), never a directory (`POLICY_DENIED`).
  A page that leaves that directory by a link is refused in place of its screen
 : no model observation, trace screen, or failure
  screen text. A file app gets no pixels: `VisionMode.Only` is `POLICY_DENIED`, and
  `Agent.AssertAsync` and a failure keep no screenshot. A file has no origin, site, or port, so `{port}` in `app.command` is
  `INVALID_CONFIG` and a command beside it needs `app.readyUrl` (`APP_URL_REQUIRED`).
- Tests: one test class per feature, one behavior per test method,
  arrange, act, assert with every assertion last (topic `writing-tests`).
  Bad: one test that adds a todo, checks it, marks it done, and checks
  again. Good: `Adds_a_todo_to_the_list` and `Marks_a_todo_as_done`, the
  second adding its todo in its arrange block; mid-way states use
  `WaitForAsync()`, not a check.
- Test isolation: each test owns its starting state and passes alone by its
  filter, twice in a row. Clean up shared server data in the framework's
  teardown, guarded so a partial setup touches nothing (`try`/`finally`
  around the creation), never at the end of a test body, and never chain
  tests across shared state or branch on `IsVisibleAsync()` or `CountAsync()`
  without a wait.
- List mutations: add two items, act on the second item shown (never the
  first), and check the first is unchanged (topic `writing-tests`, "Act on
  the second item shown").
- Agent flows and replay: when the default agent (or a selected named
  agent) configures a model or executor, default to `Agent.ActAsync` for UI
  actions (data in `Params`, `Values.Unique(...)` for run-unique values) and
  end with a verifying matcher or `Agent.AssertAsync`, so replay caching
  records the eligible `ActAsync` steps (reads, `Expect.Poll`, and
  plain-value checks confirm nothing). Reserve `Screen` actions for
  low-level mechanics (keyboard shortcuts, drag offsets, empty submits), a
  sign-in setup test, or a config with no model. Split `ActAsync` only when
  a later step needs a known screen state, the flow risks the `MaxSteps` or
  `MaxModelCalls` budget, or a failure in the middle needs its own step
  boundary (topic `agent`).
- Reuse existing code: extend or import the existing tests, helpers, and
  page objects instead of duplicating setup or locators.
- Agent instructions: one behavior and one goal per test, the wording on
  screen, real values in `Params`. An `ActAsync` instruction can give
  several steps toward its goal: name the fields, options, and buttons the
  test depends on, and the order when it matters (topic `agent`). Do not
  join two behaviors into one test (`"add a todo and mark it done"`). Judge meaning, not phrasing. A judgment reads the text snapshot and where the screen is (its
  path on the app, or the whole address off it); the address is evidence only
  for a claim about the URL or route. When the answer is only in
  pixels (a chart, a canvas, an overlay), pass `Vision = VisionMode.On`, or
  `VisionMode.Only` for the screenshot alone (topic `agent`).
  With a screenshot the model can aim at a point: `tap_at`, `hover_at`,
  `drag_at`, `type_at`, `press_at`, and `select_at` take pixels of the latest
  screenshot, for a target the tree does not list (a shape on a canvas, a pin on
  a map). A listed control under the point is acted on by id. The agent
  offers only the verbs the engine's declared action kinds unlock (a device
  engine has no `select`), and the point tools follow the verb they act
  through. On an engine
  with a keyboard (the web engine), `type_at` and `press_at` on a point on
  nothing listed tap it to focus it and go through the keyboard, and `fill`
  with no target types into the focused field (`replace` clears it first);
  `select_at` needs a listed control. On a device engine `dismiss_keyboard`
  hides the on-screen keyboard when it covers a control. On the web engine
  `resize_viewport {width, height}` sets the viewport (200 to 4096 CSS pixels per
  side), so the agent can check a layout at desktop, tablet, and phone widths;
  take a `screenshot` after it to see the layout. On the web engine a tab the app
  opens stays in the background: the action's result says so, every screen header
  names the tab (`tab 1 of 2`) while several are open, and `switch_tab {tab}` and
  `close_tab {tab}` (numbered from 1 in the order the tabs opened) move between
  them (topic `agent`). Tell the agent to prefer ids (topic
  `agent`). `press` takes `times` (1 to 20) to repeat a key in one call, and
  five failed calls in a row leave the agent only `complete_step` (topic `agent`). Once
  the step shows pixels, an action that leaves the listing as it was but moves
  the screenshot is reported as `listed nodes unchanged; the screenshot
  changed` (a drawn effect, such as a canvas repaint), and the control is
  blamed (`had no visible effect`) only when the image stood still too.
- `ActOptions.OnAction` runs after each action of an act, once the screen
  settles, replayed actions included. Use it to observe (log, screenshot),
  never to drive the app. It is awaited and counts toward `Timeout`. A throw
  fails the step with `agent.act onAction failed: ...`, and a check inside it
  never confirms the act. `TapAtActionEvent`, `HoverAtActionEvent`, and
  `DragAtActionEvent` carry `Point`, or `From` and `To`, in the space of
  `Screen.TapAtAsync`, replayed too; `ActionEvent.ActionName` is the action as
  an enum (topic `agent`). `ActionEvent.Summary` is the summary the trace
  stores for the action, so the event, a trace and a replay hand-off notice
  read the same prose.
- `ActOptions.OnBeforeAction` runs before each action, replayed ones included,
  with the same `Index` the action's `OnAction` event gets. Use it to capture
  the screen an action started on (`App.ScreenshotAsync`). It does not wait
  for the screen to settle. A throw fails the step before the action runs,
  with `agent.act onBeforeAction failed: ...` (topic `agent`).
- URL patterns (`Browser.WaitForURLAsync`, `RouteAsync`, `UnrouteAsync`, `WaitForResponseAsync`, `WaitForRequestAsync`) use
  Playwright's URL glob grammar: `*` within one path segment, `**` across `/`, `{a,b}` for either, `\` to escape. `?` is a literal,
  so a query string reads as written, and a string with no wildcard matches that URL exactly. A relative glob resolves against
  `app.url`, and a glob matches a character the browser percent-encodes (non-ASCII text, a space, `"`, `<`, `>`, `` ` ``, `^`, `'`,
  and an escaped `\{` or `\}`) written as itself. A nested or unbalanced `{` is `INVALID_ARGUMENT`. `Expect.That(Browser).ToHaveURLAsync`
  compares a string exactly and reads no glob.
- End every test that runs an agent goal with a verifying check: a locator
  matcher (`Expect.That(locator)`, which reads at 0, 20, and 50 ms, then every
  100 ms from its start), an engine matcher
  (`Expect.That(Browser).ToHaveURLAsync`), or `Agent.AssertAsync`. A passing
  one confirms every `ActAsync` before it, so they can be recorded and
  replayed without model calls, and so do `locator.WaitForAsync`,
  `Browser.WaitForURLAsync`, and `Agent.WaitForAsync`. Reads,
  `Expect.Poll`, and plain-value checks confirm nothing (topic `agent`,
  "The replay cache").
- `App.ScreenshotAsync(label)` keeps a redacted evidence screenshot under the
  attempt's `screenshots/` and returns the absolute path of the file it wrote.
  It masks secure fields only, after a `Secret` fill too (topic
  `writing-tests`). The screenshots a model sees (`Vision`, the agent's looks,
  `e2e mcp`, `e2e explore`) work the same way: a generic secret filled into a
  plain input, or a value the app shows outside a secure field (a
  show-password toggle, a toast), is in the image and reaches your model
  provider, so use test credentials. With `Connect` and `ReconnectEndpoint` the engine registers
  its selector engines in the browser's default context on every connect and
  reconnect, so the mask also covers secure fields inside closed shadow roots.
- Inert content: the agent doesn't see an element with the `inert` attribute and everything under it, nor everything outside a modal `<dialog>` opened with `showModal()` or a `show-modal` command (with several open, only the one shown last stays; when e2e can't tell which one that is, it leaves out nothing). Locators still find inert content, and `ToBeVisibleAsync` still passes.
- The `e2e mcp` `screenshot` tool takes an optional `path`: a `.png` inside the
  project, relative to its root. It saves the same masked capture there and
  returns the absolute path. A path outside the project, a hidden file, or one
  under a hidden directory is `POLICY_DENIED` (topic `mcp`). When the engine records video, `start_recording {name?}` and `stop_recording` record the app for a person to watch and save the files under `.e2e/videos/<session>/` (topic `mcp`).
- `App.StartRecordingAsync(new RecordingOptions { Name })` and
  `App.StopRecordingAsync()` record one span, such as a transition, and return
  the videos (`RecordedVideoFile.Path` or `RecordedVideoLink.Url`). They fail
  with `UNSUPPORTED_CAPABILITY` while the test's `video` records, so leave
  `video` off for that test (topic `writing-tests`).
- Shape the agent for this app: `context` for the vocabulary the screens
  use, `system` for how it works, named agents under `agents`. A screen over
  the agent's `maxObservationBytes` (default 262144) is cut with an
  `[observation truncated ...]` marker, and a request over `maxInputTokens`
  (default 64000) fails before the model call of a built-in judgment; a custom `ToolLoop` sends its own requests and is not checked first (topic `agent`). A custom `IAgentModel` returns its token counts in `ModelResponse.Usage` (`ModelCallUsage`); the step report marks a step `adapter-upper-bound` when a call returns none (topic `agent`). A different brain
  is an executor: your own tools in a `ToolLoop` (with the built-in actions from `AgentTools.CreateGrammarTools` if you want them), an `IStepExecutor`, or
  `AcpExecutor.ClaudeCode()`, `AcpExecutor.Codex()`, or `AcpExecutor.Create(command, args)` from the `E2E.Acp` package, which run every agent step and `Explore` on a coding agent over the Agent Client Protocol (the presets need Node and the agent's npm adapter; topic
  `agent`). Every built-in prompt of a test carries the test's title
  (`Test: <name>`), judges included (a custom executor reads `context.Attempt.TitlePath`), so name a test for what it covers, not
  for the verdict you expect (topic `agent`).
- `run.exitCode` in `report.json` is the worst exit code of the results. An attempt marked `cleanup: "failed"` adds its cleanup error's code, usually 3, even when the test passed. A test that failed or timed out and whose retry was interrupted keeps that verdict (`failed` or `timed-out`), and the run still reads `interrupted` with exit code 130: any attempt a user cancel ended sets the run's interrupt flag, as upstream's `interruptController.signal.aborted` does; the xUnit and NUnit adapters pass the cancellation of a cancelled test on, so the flag is set under them too (topic `running`).
- `.e2e/` is output (`report.json`, `results/`, `cache/`); read it, never edit it. Commit `.e2e/cache/` to share replays. The cache key changed in the version that added the `trace-1` key: recordings from an older version no longer match and must be re-recorded once (topic `running`).
- To show a run to people, a reporter (listed in `reporters` of `e2e.config.json`, topic `setup`) can turn `FinishedRun.Report` into one markdown page for a pull request comment or a job summary: `MarkdownReport.RenderMarkdownReport(run.Report, new MarkdownReportOptions { ArtifactsUrl = ..., SourceUrl = (file, line) => ..., Title = ... })` (`E2E.Reports`; upstream's `renderMarkdownReport`). It is a pure function of the report: it reads only the public `Report`, writes no file, and posts nothing (topic `setup`). To post it as a pull request comment from GitHub Actions, add `E2E.GitHub` and list `"E2E.GitHub.GitHubReporter, E2E.GitHub"` in `reporters` of `e2e.config.json` (upstream's `github()` reporter): it writes the job summary and keeps one comment per project, workflow, and job, and `e2e explore` runs it too, with a comment of its own (the `e2e` tool ships `E2E.GitHub`), and needs `GITHUB_TOKEN` in the step's `env` and `permissions: pull-requests: write`; `options.key` of the entry, or `E2E_GITHUB_KEY`, tells matrix jobs apart (topic `setup`).
- To hand the artifacts an attempt registers (a download, a video file or link, a screenshot or log the test attaches) to your own store as it is produced, implement `IArtifactStore` and call `E2EConfig.WithArtifactStore` on the config (a fixture and `E2EHost.OpenAsync` read it), override `ArtifactStore` on the fixture, or set `E2ESessionOptions.ArtifactStore` (upstream's `artifacts.store`; code, not a config key). `PutAsync(StoredArtifact)` gets `Bytes`, `Sha256`, the report-relative `Path`, `Redaction` (`Complete` or `Incomplete`: a store that exports only what the runner vouches for keeps back an `Incomplete` artifact, a video or a download the runner did not rewrite) and the `RunId`, `TestId`, `AttemptId`, `StepId` it belongs to, and returns a reference the report records as `ref` beside the local path. `PutLinkAsync(StoredArtifactLink)` gets a provider-hosted video (a link, no bytes: `Url`, `MediaType`, the same identity fields, `Kind` always `Video` and `Redaction` always `Incomplete`); a passed attempt's link under `retain-on-failure` is never handed over. An artifact whose file never appeared or could not be read stays recorded without `path`, `size`, and `sha256` and carries `redaction: incomplete`; check for `path` before reading. Without a store files stay local only. The automatic failure screen text and failure screenshot are not handed to a store yet; they stay local. A failed or empty store call never fails the run; the artifact keeps its local path and has no `ref` (topic `setup`).
