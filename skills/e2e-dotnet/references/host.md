# Running sessions from your own runner

## Contents

- Open a host and a session
- The options
- Closing: the failures it returns
- Steps and the report
- Limits
- Launch without a config or a runner

`E2EHost` (upstream's `openHost`) is for a test runner that is not NUnit or
xUnit and wants isolated per-test sessions: it loads the config, starts the
target's services, prepares the engine, and opens one `E2ESession` at a
time. The NUnit and xUnit v3 base classes do not need it.

## Open a host and a session

```csharp
await using var host = await E2EHost.OpenAsync(new OpenHostOptions { Cwd = projectDir });
await using var session = await host.OpenSessionAsync(new OpenSessionOptions { Name = "home screen" });

await session.Fixtures.Screen.NavigateAsync("/");
await Expect.That(session.Fixtures.Screen.GetByRole("button", "Sign in")).ToBeVisibleAsync();
```

`session.Fixtures` is the same `TestContext` as `session.Context`. Open sessions
one after another: a host has one opening, live, or closing session at a time.
A session is `E2ESession`, with `RunId`, `AttemptId`, `Target`, `ArtifactsDir`,
`TracePath`, `Steps()`, `Report()`, and `CloseAsync()`.

## The options

`OpenHostOptions`:

| Member | Holds |
| --- | --- |
| `Cwd` | Where the config file is searched for upward. Default: the current directory |
| `Config` | An `E2EConfig` value (`E2EConfig.Parse(json, projectRoot)`), used instead of a file. Its `ProjectRoot` is the project root |
| `ConfigPath` | A config file, relative to `Cwd`. It is loaded fresh for each host |
| `Target` | The target to open. It may be left out only when the config declares one target (several without it is `TARGET_REQUIRED`; an unknown name is `UNKNOWN_TARGET`) |
| `Env` | The variables the config and the engine read. Default: the process environment |
| `Headed` | A visible window for a `web` target |
| `OnNotice` | `(target, line)` for provisioning, leases, and app processes. It must not throw |
| `EngineFactory` | .NET-only. Builds the engine of the selected target. A config file holds no engine, so a `web` target gets a `WebEngineAdapter` and any other platform, or a test engine, comes from here |

`OpenSessionOptions`: `Name` (required; untrusted text, never a raw path),
`Timeout` (counted from open; default the config's `timeout`; zero, negative,
or infinite is `INVALID_CONFIG`), `Agent`, and `OnStep`, which gets each
`E2E.Reports.StepProgress` as the step runs and must not block or throw. Its
`Start` progress has `Source`, the line of the project that called the step.

The token you pass to `OpenAsync` cancels provisioning, initialization, and every
session's operations; `CloseAsync` still releases. A cancel during provisioning
waits for it to settle, up to `cleanupTimeout`, before `OpenAsync` fails;
provisioning still running then keeps the engine busy until it settles. The token you pass to
`OpenSessionAsync` cancels that opening. A cancel stays an
`OperationCanceledException`. A session whose operation that cancel cut ends as
`interrupted`, not passed: its trace says so, and a `retain-on-failure` video is kept.
Any other opening failure is a fresh exception with
only its code, category, and message, redacted of the config's secrets.

## Closing: the failures it returns

`session.CloseAsync()` ends the session once and returns
`IReadOnlyList<Exception>`: the soft assertion failures (one `ASSERTION_FAILED`),
the steps the test left running (`STEP_NOT_AWAITED`, and their work is
cancelled), and the cleanup failures. A second call returns the same list. Check
`E2EException.Code` for the code. `DisposeAsync` closes and then throws the
failures as an `AggregateException`, always, even for one. After a session whose cleanup failed, a failed launch whose engine could not end what it opened, or an open cut off while the engine still ran it,
the host refuses another (`ENGINE_FAILURE`): what it left may be unclean. A failed launch's cleanup failure comes back from `host.CloseAsync()`. A soft
failure or an un-awaited step does not do that. `host.CloseAsync()` and `DisposeAsync` do the same for the host.

A hosted session has no test body to fail, so its steps decide the verdict: with no timeout, soft failure, or un-awaited step, the first step that did not pass (failed, `blocked`, timed out, or cancelled) makes the attempt non-passing. That verdict drives the trace and the `video` mode: under `retain-on-failure` a session whose agent step ended `blocked` keeps its video. The host reads `agents.default`'s executor from a config you build with `E2EConfig.WithExecutor`, as the runner does.

## Steps and the report

`session.Steps()` returns the timeline as `E2E.Reports.ReportStep`, the typed
form of what `report.json` holds for each step. `Report()` returns the whole
attempt once the session is closed. `TracePath` is where the trace page is
written when the session closes. A hosted session always writes it, whatever the
trace mode. The page stands alone: it has no `report.json` to point at.

## Limits

- The engine starts and is disposed once for each session, not once for the host.
- `E2EHost<TFixtures>.OpenAsync(engine, options)` takes an engine that contributes fixtures (`IEngine<TFixtures>`): its sessions are `E2ESession<TFixtures>`, whose `Fixtures` holds what the engine contributes and whose `Session` is the hosted session. A plain `E2EHost` has no `extend`, so its `Fixtures` has no extra members.

## Launch without a config or a runner

For a script, a scraper, or a bot there is no config file and no report: `Launch.LaunchAsync` (upstream's `launch` from `@e2e-dev/core`) takes an engine and
the app, prepares it, and returns the first `Context` on one worker. It also takes an `EngineHandle` (`EngineManifest.DefineEngine(...)`) as its first argument, as upstream's `launch` takes a handle, and an `Engine<TWorkerData>` (contract v2): its `Prepare` runs first, its `Start` opens the one worker with the entry `Prepare` handed out, and each context is a handle that worker opens. `E2EHost.OpenAsync`, `E2EFixture`, `e2e explore` (`ExploreOptions.EngineDefinition`), `e2e mcp` and `e2e doctor` run an `Engine<TWorkerData>` a target declares with `WithTarget(name, engine)` as it is, and doctor runs its `Doctor`. `LaunchApp.Environment` (`test`, `staging`, or `production`; another value is `INVALID_CONFIG`) separates replay recordings and sessions for the same app, as the target's `environment` does in the config: it defaults to `test` for loopback, `.localhost` and `.test` hosts, a file URL or no URL, and `production` otherwise. To replay a local recording on a preview host, pass the same `LaunchOptions.AppIdentity` and `Environment = "test"` to both, with `CacheMode.ReadOnly` on the preview so it can't replace the shared recording. A context holds `Screen`, `App`, `Agent`, `Storage`, and `Platform`. `context.CreateAsync(new ContextOptions { Name = ..., Storage = ..., Signal = ... })` opens a sibling on the same worker, any number at once; closing a context closes only it, and the last context to close ends the engine. An engine that contributes fixtures (`IEngine<TFixtures>`) makes `LaunchAsync` return a `Context` holding them as `context.Members<TFixtures>()`. `DesktopEngine.Create()` returns an `Engine<DesktopWorkerData>` for a macOS or Windows app, whose context adds `DesktopContextMembers` (set `LaunchApp.AppPath` to a `.app` bundle or an `.exe`, or `LaunchApp.BundleId`; `Headed` or `DesktopOptions.PhysicalInput` brings the app forward; see topic `macos`). `WebEngineAdapter` is one too (`WebFixtures`): `context.Members<WebFixtures>().App` is a `WebApp`, the `App` with `BaseUrl` always set, since a web target always declares `app.url`.

```csharp
await using var context = await Launch.LaunchAsync(new WebEngineAdapter(), new LaunchOptions
{
    App = new LaunchApp { Url = "https://shop.example.com" },
    Secrets = new Dictionary<string, string?> { ["SHOP_PASSWORD"] = password },
});
await context.Screen.NavigateAsync("/signin");
await context.Screen.GetByLabel("Password").FillAsync(context.Secrets.Get("SHOP_PASSWORD"));
```

- Each launch hands its engine a random token as `HostId` (in prepare, the engine's start, and finish). A `MobileEngine` launch drives its device under `e2e-<target>-<token>-<slot>`, a session of its own (the `Session` option still names it whole), and never takes a device another session holds: boot one free device per launch, and open device launches one after another. A launch that ends without `CloseAsync`, or whose context fails to close, leaves its device held: `CloseAsync` then throws an error that names the context, and `npx agent-device close --session "SESSION"` frees it. A launch's artifact folders are `core/host-<token>-<attempt id>` under `ArtifactsDir`.
- Launches may share one engine instance, each on a worker of its own: a second `LaunchAsync` on it does not fail. Any number of contexts may be open at once on one launch.
- `LaunchOptions.OnEvent` takes the place of `OnNotice`. It gets a `SessionEvent`: `SessionEvent.Notice(Message)` for progress such as provisioning and leases, what the app did on its own: `Console(Level, Text)`, `PageError(Text)`, `Network(Method, Url, Status, Error)`, `System(Level, Text)`, and `Navigation(Line)`, and `Failure(Cause)` for a failure on a path no call awaited, such as a throwing route handler. A `Failure` can fail a call already in progress; otherwise the next call into that context fails before it reaches the engine, and if it is still pending at `CloseAsync()`, closing fails. Every event arrives with the launch's secrets redacted, and a listener that throws is ignored. `LaunchOptions.Env` is the environment the config and its secrets resolve against; an engine reads the process environment itself.
- `LaunchAsync` runs independently even inside a test (a test class that derives from `E2ETest`): the caller closes the context with `await using` or `CloseAsync()`, and its steps, screenshots, recordings, downloads, and video stay out of the test's report. Use the test's `context.CreateAsync(...)` for a second user whose steps and video belong in the report: its steps are under its `Name` (`ReportStep.Actor`, `StepProgressIdentity.Actor`), and the test closes it. A `CreateAsync` call not awaited fails the test with `STEP_NOT_AWAITED`. A launch opened at the top of a file or in a worker fixture is the caller's to close.
- `context.Secrets.Get(name)` returns a launch secret; a name `LaunchOptions` lacks returns a deferred handle that fails with `SECRET_UNAVAILABLE` when it is filled or passed to `act`, not at the lookup. A `null` entry in `LaunchOptions.Secrets` reads `E2E_SECRET_<NAME>` (from `LaunchOptions.Env`, else the process environment); a value given in code, or a function in `LaunchOptions.SecretProviders` (asked on every fill), wins over the variable.
- A secret value is at least 6 characters, and is redacted from the errors a context throws and from `Screen.TreeAsync()`.
- `LaunchOptions.Timeout` bounds an action, a wait, a read, `App.OpenAsync()` or `App.RestartAsync()`, and the engine's start (30 seconds for the first three, 120 seconds for the next two, and 60 seconds for the start, without it). A zero or infinite span is `INVALID_ARGUMENT`. There is no session deadline. `Headed` shows the browser window (a device ignores it). An operation on a disposed context fails with `CANCELLED` and the message `the context is disposed of`. `ArtifactsDir` keeps screenshots and downloads (a relative path resolves from `Cwd`); without it they go to a temp directory deleted when the last context closes. If removal fails, `CloseAsync` reports the path and reason through `LaunchOptions.OnEvent` as a `SessionEvent.Notice`, or writes `e2e: [warning] ...` to stderr without a listener; only other cleanup failures make it throw. `LaunchOptions.Signal` (and the token `LaunchAsync` takes) cancels opening and operations on every context (close each open context even after cancelling); `launch` installs no signal handlers of its own, so abort your own token from a `SIGINT`/`SIGTERM` handler.
- `context.Storage.GetAsync()` reads cookies and local storage, or app data, as one `Blob` (credentials in plaintext: keep it out of logs and version control). Pass it to `LaunchOptions.Storage`, to `context.CreateAsync(new ContextOptions { Storage = blob })`, or to `context.Storage.SetAsync(blob)`; `context.Storage.ClearAsync()` empties it. A Blob restores only on the same engine, engine version, platform, and app (`SESSION_MISMATCH`; give two addresses of one app the same `LaunchOptions.AppIdentity`, and the same `LaunchApp.Environment`), and not past the expiry its engine reported (`SESSION_EXPIRED`). An engine with no storage capability fails those calls with `UNSUPPORTED_CAPABILITY`. After `SetAsync` or `ClearAsync`, call `App.OpenAsync()` before using locators: both replace the browser user context and discard its tabs without reopening the app. Those checks and the secrets a Blob carries apply to the original in-process Blob `GetAsync` returned: a Blob reloaded from disk carries no identity, expiry, or secrets and restores unchecked, so supply its secrets again through `LaunchOptions.Secrets`.
- `LaunchApp.LinkBase` (an absolute URL or a scheme such as `shopapp://`, with no query or fragment) makes `context.Screen.NavigateAsync("/orders/42")` open `shopapp://orders/42` in the pinned app of a device engine. An absolute link opens as given; `file:`, `data:`, `javascript:`, `view-source:`, `blob:`, and `filesystem:` are `POLICY_DENIED`; an engine without a link hook, or a bad value, is `INVALID_CONFIG` at launch.
- `context.Agent` is the agent `LaunchOptions.Agents` declares, as in a test: `ActAsync`, `AssertAsync`, `WaitForAsync`, and `ExtractAsync`, with a model, judge, or executor instance per entry (a model id and provider through `new AgentConfig { ... }.CreateModel()`). A tool factory in an `Agents` entry is `INVALID_CONFIG`: a program starts no services for one to read. A built-in agent can replay recordings without a model; a live call without a model fails with `MODEL_UNAVAILABLE`, naming the call. With caching off, the check runs when the agent is selected.
- `LaunchOptions.Cache` (a `CacheConfig`: `Mode`, `Directory`, `Store`, `Strict`; default off) is the replay cache of `Agent.ActAsync`. A recording is keyed by the context name, the instruction, its params, the app, the agent, how often the context made the same call, and the previous `ActAsync` call's key in the attempt. It is saved when the context closes if the step's replay checks passed; follow an `ActAsync` with a check such as `Locator.WaitForAsync`, `AssertAsync`, or `WaitForAsync` so a later failure doesn't drop its recording. An agent step that fails drops the recordings it found unconfirmed (not when only a missing model explains it); a failed locator call of your own code drops nothing.

A launch shares its `Secrets` with every context open beside it until the worker closes, with the last context, and a context shares the values it learned while a launch is open, so a context redacts a value only another launch was given. What a context holds stays its own: its storage Blob carries the values the context knows, the launch's configured values included, and none it only borrows through shared redaction. A cause whose details alone carry a secret value is rebuilt redacted.
