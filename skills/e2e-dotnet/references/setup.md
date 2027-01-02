# Setting up e2e for .NET

## Contents

- Requirements
- Scaffold
- Subscriptions and API keys
- The config
- The app under test
- Environment variables
- App identity and environment
- Browser permissions
- Mobile targets
- Windows targets
- macOS targets
- Electron targets
- Done when

## Requirements

- The .NET 10 or 11 SDK. The packages target `net10.0` and `net11.0`.
- NUnit or xUnit v3 (or TUnit). xUnit v2 is not supported.
- Chromium, or the browser `WebEngineOptions.BrowserName` names (Firefox or
  WebKit). The first `WebEngineAdapter` launch in a test run installs the build it
  launches, so the first run needs network access.
- On a CI image that already has the browser, or with no network, set
  `E2E_SKIP_BROWSER_INSTALL=1` and install it yourself: `e2e install
  chromium --with-deps` (also `firefox`, `webkit`), or from the build output
  `pwsh bin/Debug/net10.0/playwright.ps1 install chromium`. A bare Linux image
  also lacks the browser's system libraries, hence `--with-deps`.

Full reference: docs/get-started/web.mdx.

## Scaffold

`e2e init` scaffolds the e2e side of a project from the installed `E2E.Cli`
tool; `e2e init my-app` scaffolds into a new directory. A coding agent has no
terminal, so it passes `--yes`, which asks nothing. `--yes` writes
`e2e.config.json` (the web engine and the Vercel AI Gateway as provider
`gateway`), installs this skill in `.agents/skills/e2e-dotnet`
(`.claude/skills/e2e-dotnet` symlinks to it), registers the MCP server in
`.mcp.json`, `.cursor/mcp.json`, and `.codex/config.toml`, updates
`.gitignore`, and creates the test project: a `.csproj` named after the
directory and an `ExampleTests.cs`. A flag per question overrides one default
(`--engine`, `--gateway`, `--endpoint`, `--model`, `--skills`, `--mcp`, `--ci`,
`--framework xunit|tunit` (NUnit is the default), `--install`, `--example
<name>`); `e2e init --help` lists the values. `--engine`, `--gateway`,
`--endpoint`, and `--model` apply to a new config only. The gateway question also reads `providers.json` from `main` of hardkoded/e2e-dotnet, so a provider added there is offered without a release; offline it offers the shipped list, and `--gateway` takes shipped ids only. An added provider with a `priority` is listed first and preselected. When that file names an observability reporter (this release ships none), init asks about it after the model, adds it to `reporters` with its package, and names `set <KEY>` for an unset key. Without `--model`, the wizard lists the models Vercel AI Gateway or OpenRouter serves for agent steps, in a searchable picker; offline it writes the gateway's default. `--engine electron` scaffolds an `electron` target (`app.appPath: "."`, which you point at your app) and an `ElectronTest` example; `--ci` writes no job for it, since an Electron app needs a display (`xvfb-run` on Linux). Init leaves an existing config
alone, refreshes the skill and MCP entries on a re-run, and never writes
through a symlink. A subscription gateway needs its sign-in before the first
run (`e2e login <provider>`). `--gateway claude-code` and `--gateway codex` write
`"executor": "claude-code"` or `"codex"` as `agents.default` (no `provider`,
`model`, or `system`) and add `E2E.Acp` to the test project. The agent signs in
with its own command (`claude`, `codex login`) or with `ANTHROPIC_API_KEY` /
`OPENAI_API_KEY`, and its adapter is an npm package: init's next steps name
`npm install -D @agentclientprotocol/claude-agent-acp` (or `codex-acp`).
`--model` is ignored for them.

- In a directory with a `.csproj`, init adds only the package references that
  project lacks, keeping its framework. `--install` runs `dotnet restore`;
  without it, `dotnet test` restores.
- The closing line says `dotnet run` for TUnit and `dotnet test` for the
  others: on .NET SDK 10 and later `dotnet test` refuses a TUnit project
  unless `global.json` opts into the Microsoft.Testing.Platform runner.
- In a new config with the web engine, init reads the `package.json` nearest
  above the test project. With `next` (or `vite`) and a `dev` script, the web
  target gets `app.url`, the dev server's; init prints it and the command that
  starts it, or warns and keeps the default URL when it cannot read a fixed
  port. The JSON config starts nothing: declare a `server()` service in code
  (docs/frameworks/nextjs.mdx; docs/reference/cli.mdx, "Vite apps").

By hand:

```bash
dotnet new nunit -n MyApp.E2E
dotnet add MyApp.E2E package E2E
dotnet add MyApp.E2E package E2E.NUnit
```

For xUnit v3, see topic `writing-tests-xunit`. Topic `writing-tests-nunit`
covers the NUnit base class.

Install the `e2e` tool for subscription logins and the MCP server (in a clone
of the e2e-dotnet repo, run it as `dotnet run --project src/E2E.Cli --
<command>`; a local tool runs as `dotnet e2e <command>`):

```bash
dotnet tool install --global E2E.Cli
```

`e2e doctor` checks the setup without starting an app or a session (on Linux,
with `ChromiumSandbox` on, it starts the installed Chromium briefly). It exits 2 when a
check failed, and `--check-model` calls each model once to prove it answers.
For the web engine it fails a headed run on Linux without a display server, a
Chromium whose sandbox cannot start, and a malformed download host
(`PLAYWRIGHT_<BROWSER>_DOWNLOAD_HOST`, else `PLAYWRIGHT_DOWNLOAD_HOST`) when a
download is still due.
`e2e install` is upstream's `e2e-web install`; an unknown option or browser
exits 2.

A failed check says how to fix it. A failed browser install names the cause it can tell (TLS
inspection, network, disk, permissions, a cut download) and the variable that fixes it; run
`e2e doctor` again afterwards.

Full reference: docs/coding-agents.mdx, docs/reference/cli.mdx, docs/docs/doctor.mdx.

## Subscriptions and API keys

Pick the model in `agents.<name>.provider` and `model`:

| Goal | `provider` | Auth |
| --- | --- | --- |
| Claude on a subscription | `copilot` | `e2e login github-copilot` (reuses `gh auth token`, or your own `--client-id`) |
| OpenAI on a subscription | `chatgpt` | `e2e login openai` (`--device` without a browser) |
| OpenCode Console (Zen and Go) | `opencode-console` | `e2e login opencode-console`, or `OPENCODE_API_KEY`. The login is sent only over `https:` to `opencode.ai` (and hosts under it); a workspace config routing a model elsewhere fails `MISCONFIGURED` |
| SuperGrok or X Premium+ | `grok` | `e2e login spacexsi` |
| Claude on an API key | `anthropic` | `ANTHROPIC_API_KEY`, a workspace key (`sk-ant-api03-...`) |
| OpenAI on an API key | `openai` (the default) | `OPENAI_API_KEY` |
| Other | `openai-responses`, `azure`, `google`, `bedrock`, `xai`, `openrouter`, `gateway`, `openai-compatible` | The provider's key; `bedrock` takes `AWS_BEARER_TOKEN_BEDROCK`, `AWS_ACCESS_KEY_ID` and `AWS_SECRET_ACCESS_KEY`, or the AWS credential chain |

- Get model ids from `e2e models <login>`. Copilot uses a dot
  (`claude-sonnet-5.5`). The Anthropic API uses a dash (`claude-sonnet-5-5`).
- `apiKeyEnv` overrides the provider's variable. Remove it when you change
  `provider`, or the client sends no key and gets a 401.
- A model GitHub Copilot does not serve to the account (common on Copilot
  Free, which serves models through auto selection only) fails the step with
  `MODEL_UNAVAILABLE` naming the model (a model-less custom executor fails only `WaitForAsync` and `ExtractAsync` this way, and not when it answers them itself as `E2E.Acp` does), though `e2e models github-copilot`
  lists it. Pick another id or an API provider.
- A Claude Pro or Max plan cannot serve the agent. Use Copilot or an API key.
- A model request that fails on the network or with a 408, 409, 429, or 5xx
  answer is sent again up to 5 times.
- Logins live in `~/.config/e2e/oauth.json`, the file upstream's
  `e2e login` writes, so a login made with either tool serves both.
- Subscriptions are for local runs. Use API keys in CI.

Full reference: docs/features/signing-in.md, docs/reference/environment.mdx.

## The config

`e2e.config.json` sits in the test project folder. `E2ETest` finds the
nearest one above the test assembly, then above the working directory. An
unknown key fails with `INVALID_CONFIG`; so do `tests` and `workers` (the test
framework owns both).

```json
{
  "targets": [{ "platform": "web", "app": { "url": "http://127.0.0.1:3000" } }],
  "actionTimeout": 15000,
  "agents": {
    "default": {
      "provider": "copilot",
      "model": "claude-sonnet-5.5",
      "context": "Facts about the app the model should know, such as which data it must not change."
    }
  },
  "cache": { "dir": ".e2e/cache" },
  "secrets": { "admin-password": null }
}
```

- `targets` holds one or more entries (several need `E2E_TARGET` to pick one for a run), each with `name`, `platform` (`web`, `ios`, `android`,
  `windows`, or `macos`), and `app`. A web `app` takes `url` or
  `service`, and `basicAuth` (`username`, `password`: a string of at least 6
  characters, redacted as the secret `<target>.basicAuth.password`; in code a
  `Secrets.Get` handle works too) for an HTTP Basic gate on `url`; a device or Windows target takes `appPath` and `bundleId`; any
  target takes `appIdentity` and `environment`; a device target takes
  `linkBase`; `launchArguments` and `permissions` as the platform allows. A
  URL without a scheme gets `https://` (`http://` for localhost); plain HTTP
  is allowed on loopback hosts only, and userinfo, a query, or a fragment is
  `INVALID_APP_URL`.
- Defaults worth knowing: `timeout` 120000 per test, `launchTimeout` 60000,
  `actionTimeout` 30000, `expect.timeout` 5000 (older spelling
  `assertionTimeout`), `expect.poll.intervals` `[100, 250, 500, 1000]` for the
  pauses between `Expect.Poll` reads (a call's own `Intervals` wins),
  `retries` 0. Every
  timeout is at most 2147483647 ms, else `INVALID_CONFIG`. `retries` is
  checked but not used: retries come from NUnit `[Retry]`.
- `cache` is `read-write` by default; CI demotes it to `read-only`.
- `secrets` are values the model never sees; `null` requires
  `E2E_SECRET_<NAME>`. `credentials` declares accounts, each `{ username,
  password }`; `E2E_USER_<NAME>_USERNAME` and `E2E_USER_<NAME>_PASSWORD` win
  over the config. The password is the secret `<name>.password` (at least 6
  characters), redacted from the model's prompts, reports, errors, and cache
  entries, but not from your own app process's output.
- `trace` and `video` choose which attempts record (`off`, `on`,
  `retain-on-failure`, `on-first-retry`, `on-all-retries`; defaults
  `retain-on-failure` and `off`). `E2E_TRACE` and `E2E_VIDEO` win over the
  target's key, which wins over the config root's. A video keeps whatever the
  screen shows, secrets included, so keep it `off` unless you need it. A
  `video` mode on a target is required of its engine (`UNSUPPORTED_CAPABILITY`
  when the opened session cannot record); one at the root or in `E2E_VIDEO` skips an engine
  that cannot. The port writes no trace page yet.
- `output` (default `.e2e`) must be a directory inside the project, not the
  project root, and apart from the cache directory.
- `failOnAppError` (default `false`) fails a test with `APP_ERROR` when the app
  threw an error nothing caught and the test passed otherwise. Set it at the
  config root or on a target; it counts the errors `app.errors` reads in the
  test's context and every context it opened with `LaunchAsync`
  (`console.error` does not count). Config root `failOnAppError` is inherited
  by targets whose own `failOnAppError` is unset; a test or class overrides it
  with `[FailOnAppError]` or `[FailOnAppError(false)]` (see the framework
  topics). Each member of a `[Serial]` class is checked on its own. It runs
  after the body, hooks, and teardown, closes the contexts the test left open
  first, and quotes the first three errors with secrets redacted. A test that
  already failed, skipped, timed out, or was interrupted keeps that result; a
  failure during the body captures the failure screen before teardown. A test
  that turns it on for a target whose engine reports no errors (or creates a
  context there) fails with `UNSUPPORTED_CAPABILITY` once the handle opens. In
  the in-memory runner every configured target runs, and a test or class
  `targets` option keeps it to the targets it names; the closest option wins
  (a test's overrides its enclosing describe's, so a test naming B runs on B
  even when its group names A).
- `open_session {test}` in `e2e mcp` runs the test's `[TearDown]` and final app
  error check at `close_session`, not when the test stops; their failures show
  as `Cleanup (afterEach)` lines.
- `failOnSkippedFailure` and `maxDuration` are checked and carried but not
  used: the port has no runner to act on them.
- Tests that run in parallel share the app's server data: give each test
  records of its own (topic `writing-tests`, "Each test owns its starting
  state and passes alone"), or run them one at a time when the app keeps one
  shared state (one cart, one profile) that no test can own.
- Some upstream config values are code in the port, set on `E2EConfig`:
  `WithService(name, Define.DefineService(start))` (docs/docs/services.mdx),
  `WithSecretProvider`, `WithCredential`, `WithArtifactStore(store)`,
  `WithModel(model, judge)`, `WithCacheStore(store)` (an `IStepCache`; it
  ignores `E2E_CACHE_DIR`, and CI does not demote an unset mode), and
  `WithReporter(reporter)`. A fixture overrides most values with a virtual
  property of the same name (`BaseUrl`, `CacheMode`, `ActionTimeout`);
  override `Config` to replace the whole config and `CreateAgents()` for named
  agents.

Full reference: docs/get-started/core-concepts.md.

## The app under test

The target declares the app's `url`. `Screen.NavigateAsync(path)` resolves a path
against it. Without a URL, `Screen.NavigateAsync` takes absolute URLs only on a
browser target; a device target with `app.linkBase` also opens a path.

### Start the app

`e2e.config.json` starts no app: `app.command` and `app.readyUrl` are
`INVALID_CONFIG`, and port `0` in `app.url` is `INVALID_APP_URL`. Start the app
yourself, or let the tests start it with a `server()` service set in code, with
`AutoStart = false`:

```csharp
private static readonly E2EConfig WebConfig = E2EConfig
    .Discover()
    .WithService(
        "app",
        Define.Server(
            new ServerOptions
            {
                Executable = "pnpm",
                Args = ["dev"],
                Port = 3000,
                ReuseExisting = true,
                Log = ".e2e/logs/app.log",
                AutoStart = false, // start only for targets that use it
            }
        )
    );

protected override E2EConfig Config => WebConfig;
```

Name the service in each target that uses it, or it never starts:

```json
{ "targets": [{ "name": "web", "platform": "web", "app": { "url": "http://localhost:3000" }, "needs": { "app": true } }] }
```

`"app": { "service": "app" }` in place of `url` does the same and opens the
server's own URL. Without `AutoStart = false` the server also starts for runs
of other targets only, and if it can't start or crashes, their tests stop too.
`e2e explore`, `e2e mcp` and `e2e session` load the file without your code and
refuse a name only the code adds: if you also use them, name the service in a
file that only the tests load.

- The first test that runs starts the server and polls `ReadyPath` (default
  `/`) for a 200 to 499 status within `StartupTimeout` (default 60 s); later
  ones share it. Never ready is `APP_UNREACHABLE`.
- The port has no runner, so the tests of a process hold the server until the
  run ends. Add the run fixture to stop it then: in NUnit, a `[SetUpFixture]`
  outside any namespace, `public sealed class AppServers : E2ERunFixture;`
  (`E2E.NUnit`); in xUnit v3, `[assembly:
  AssemblyFixture(typeof(E2E.XUnit.V3.E2ERunFixture))]`; in TUnit, a public
  class with a public parameterless constructor, `public sealed class
  AppServers : E2ERunFixture;` (`E2E.TUnit`), which a test-session hook finds
  by reflection.
- When the config names a service only the code adds, derive the run fixture
  (in xUnit, register the derived type) and override its `Config` to return the
  same config, with `WithService` (make `WebConfig` above `internal`). The
  default loads the file without it, so a run that selects tests (`[Only]`,
  `[Fixme]`, last-failed, changed-since) fails with `INVALID_CONFIG`.
- `Executable` is started directly, never through a shell, and each `Args`
  entry is passed as it is: name the server itself, not a wrapper script, and
  on Windows `pnpm.cmd` is not `pnpm`.
- The child gets only `PATH`, `HOME`, the temp-directory variables,
  `SystemRoot` and `COMSPEC`, and `Env`. Pass the rest through `Env`, or name
  host variables in `InheritEnv` (`["DATABASE_URL", "STRIPE_*"]`). Model keys
  and `E2E_USER_*` values are never inherited unless a name or prefix matches
  them.
- Output is discarded unless `Log` names a file inside the config's directory,
  such as `.e2e/logs/app.log`; without it a server dying on boot is invisible.
- A URL answering before the spawn is `APP_ALREADY_RUNNING`; `ReuseExisting`
  attaches to a running dev server (CI ignores it).
- Without `Port`, each run takes a free one: pass it with `ArgsFunction` or
  `EnvFunction`, and name the service in the target (`"app": { "service":
  "app" }`). The CLI (`e2e explore`, `e2e mcp`, `e2e session`) runs no code, so
  it refuses such a config.

For an app started elsewhere, point `app.url` at it and start it before
`dotnet test`.

Full reference: docs/reference/errors.mdx.

### The web engine

`WebEngine.Create` takes `WebEngineOptions`. Override `CreateEngineDefinition()` to set them:

```csharp
protected override IEngineDefinition? CreateEngineDefinition() => WebEngine.Create(new WebEngineOptions
{
    Locale = "de-DE",
    TimezoneId = "Europe/Berlin",
});
```

A target engine, or one passed to `Launch.LaunchAsync` or `Launch.Prepare`, whose `Name`, `Version` or `Platform` is blank, or whose `AppIdentity` is null, is refused (`INVALID_CONFIG` for a target, `INVALID_ARGUMENT` for a launch). `CreateEngineDefinition()` takes any `Engine<TWorkerData>`, such as `DocumentEngine.Create(world)`; override `CreateEngineHandle()` instead to supply an `EngineHandle`, served as it is. A web engine a fixture builds starts and ends with each attempt.

`BrowserName` picks the browser, `Headless` follows `E2E_HEADLESS`, and
`Touchscreen = true` emulates a touchscreen on Chromium (touch taps and
gestures, `(pointer: coarse)`, `(hover: none)`; `UNSUPPORTED_CAPABILITY` on
Firefox or WebKit, `INVALID_CONFIG` on a persistent context),
`Headers`, `app.basicAuth`, `Connect`, and `Browser` have their own rules, and `DeviceScaleFactor` (default 1, needs a `Viewport` size) renders at device pixels for `Screen.ScreenshotAsync()` only and sets the scale of a headed Chromium window launched for that viewport (so `1` looks soft on Retina; start a `Connect`ed Chromium with `--force-device-scale-factor` set to the same value, or clicks in nested cross-site iframes can miss)
(docs/reference/web.mdx, "WebEngineAdapter options"). On Electron,
`ElectronOptions.Touchscreen = true` emulates a touchscreen in every window and
frame for touch taps and gestures. To test without a browser or
model, override `CreateEngineDefinition()` to return `DocumentEngine.Create(world)` and `CreateModel()`
to return a scripted `IAgentModel`.

Hosted browsers the port ships: Kernel (`E2E.Kernel`, `new KernelProvider()`,
`KERNEL_API_KEY`), TestMu AI (`E2E.TestMu`, `new TestMuBrowsers()`,
`LT_USERNAME` and `LT_ACCESS_KEY`), and Revyl. Set `Viewport = null` for each.
Options and limits: docs/reference/web.mdx ("Hosted browsers"); Revyl:
docs/integrations/revyl.mdx.

Full reference: docs/reference/web.mdx.

### Reporters

`reporters` in `e2e.config.json` lists `E2E.Reports.Reporter` types; they run
after the last test with the run fixture (`E2ERunFixture`). `ctrf` is built in;
`E2E.GitHub.GitHubReporter` posts a pull request comment. A reporter that shows the run in the terminal overrides `Interactive`; without one the run prints its run errors to stderr. Details:
docs/reference/runner.mdx, "Reporters".

Full reference: docs/docs/index.mdx, docs/integrations/github.mdx.

## Environment variables

`E2E_USER_<NAME>_USERNAME` and `E2E_USER_<NAME>_PASSWORD` set the account
`Credentials.User(name)` returns (`<NAME>` uppercased, every character outside
A-Z and 0-9 becomes `_`). `E2E_SECRET_<NAME>` overrides `secrets.<name>`.
Provider keys (`OPENAI_API_KEY`, `ANTHROPIC_API_KEY`, or the variable
`apiKeyEnv` names) are read by the provider. `E2E_HEADLESS=0` shows the
browser, `E2E_SKIP_BROWSER_INSTALL=1` skips the install, `E2E_TRACE` and
`E2E_VIDEO` set a recording mode, and `CI` switches the CI defaults (a
`read-only` cache). The `E2E_WEB_BROWSERS_*` variable is internal: never
set it by hand.

## App identity and environment

`appIdentity` names the app under test and keys the replay cache and saved
sessions (the engine names it when unset); `environment`
is `test`, `staging`, or `production`. Defaults and when to declare them:
docs/reference/config.mdx, "App identity and environment".

## Browser permissions

A web target's `app.permissions` grants browser permissions (`grant` only) to
every page, such as `clipboard-read` and `clipboard-write`.

Full reference: docs/get-started/web.mdx ("Granting browser permissions", with the name lists).

## Mobile targets

iOS and Android are driven by `MobileEngine` in the `E2E.Mobile` project.
Install `E2E.Mobile.NUnit`, `E2E.Mobile.XUnit.V3`, or `E2E.Mobile.TUnit`,
declare the app as `"targets": [{ "platform": "ios", "app": { "bundleId":
"...", "appPath": "..." } }]`, and derive from its `MobileAppTest`. It needs
Node 22.12 or newer, and a simulator or emulator that no other
agent-device session holds (agent-device boots a shut-down one when none is
booted). For device selection, `MobileContext.UnstableRaw`,
hosted Limrun devices, and known limits, read [mobile.md](mobile.md).

Raising `TransitionMilliseconds` gives a changing screen longer to settle.
Within one `Screen.ScrollUntilVisibleAsync` call, repeat swipes cap that wait
at 500 ms. A replayed `scroll_to({ text })` caps them the same way once a
complete screen read shows a new page of content; a small change, such as one
line, does not count. The first swipe, swipes on a specific list, and later taps
keep the configured budget.

Full reference: docs/get-started/mobile.mdx and docs/reference/mobile.mdx.

## Windows targets

Windows desktop apps are driven by `WinAppEngine` in the `E2E.WinApp`
project, through Windows UI Automation. Install `E2E.WinApp.NUnit`,
`E2E.WinApp.XUnit.V3`, or `E2E.WinApp.TUnit`, declare the app as `"targets":
[{ "platform": "windows", "app": { "appPath": "bin/MyApp.exe", "bundleId":
"MyApp" } }]` (`appPath` is the executable to launch, `bundleId` its process
name), and derive from its `WinAppTest`. It runs on Windows only and needs an
unlocked desktop. A test project on plain `net10.0` adds
`<AssetTargetFallback>$(AssetTargetFallback);net10.0-windows7.0</AssetTargetFallback>`
and `NU1701` to `NoWarn`. For the `Window` fixture, the agent tools, and known
limits, read [windows.md](windows.md).

Full reference: docs/get-started/windows.mdx.

## macOS targets

Native macOS apps are driven by `DesktopEngine` in the `E2E.Desktop` project,
through the macOS Accessibility API. The same engine drives Windows apps from
code (`"platform": "windows"`, `app.appPath` an `.exe`), see
[macos.md](macos.md#on-windows). Install `E2E.Desktop.NUnit`,
`E2E.Desktop.XUnit.V3`, or `E2E.Desktop.TUnit`, declare the app as `"targets":
[{ "platform": "macos", "app": { "appPath": "build/MyApp.app" } }]`
(`bundleId` names an installed app instead), and derive from its
`DesktopTest`. A `macos` target runs on macOS only, and the app that starts the
tests needs the Accessibility permission (and Screen Recording, for screenshots). For the
desktop context, the options, and known limits, read [macos.md](macos.md).

Full reference: docs/get-started/macos.mdx.

## Electron targets

Electron apps are driven by `ElectronEngine` in the `E2E.Electron` project,
through the app's DevTools pipe and the in-page reader the web engine uses. Install
`E2E.Electron.NUnit`, `E2E.Electron.XUnit.V3`, or `E2E.Electron.TUnit`, declare
the app as `"targets": [{ "platform": "electron", "app": { "appPath": "." } }]`
(`appPath` is the app's directory or main script; a packaged app has none, and
`ElectronOptions.ExecutablePath` names its binary instead), and derive from its
`ElectronTest`. **Electron support is experimental**: pin the package to an
exact version. The engine launches the project's `electron` package (a missing
binary is downloaded with the package's `install.js`, so `node` must be on the
`PATH`), runs on Linux, macOS and Windows, and on Linux CI needs
`xvfb-run --auto-servernum`. The app gets a minimal environment: pass what it
needs with `ElectronOptions.Env`. `app.url`, `app.bundleId`, and
`app.permissions` are refused.

`App.OpenAsync()` launches the app on an empty user-data directory of the
attempt's own; `App.RestartAsync()` keeps the data, `Context.Storage.ClearAsync()`
empties it and leaves the app closed until the next `App.OpenAsync()`. An Electron target's context is a `WindowContext`. The engine adds members where upstream has them:

- `App.Members<ElectronApp>()` (`ElectronApp` on `ElectronTest`): `UserDataDir`, `EvaluateAsync` (main-process JavaScript), and `Menu`.
- `ElectronContext` (`context.Members<ElectronContextMembers>()`): `WaitForDownloadAsync` and `OnDialogAsync`.
- `screen.Members<ElectronScreenMembers>()`: `UrlAsync`, `WaitForUrlAsync`, `Locator`, `EvaluateAsync`, `ReloadAsync`, and `Mouse`, on that screen's window.
- `(ElectronKeyboard)screen.Keyboard`: `PressAsync` (with `new ElectronPressOptions { Native = true }` for a macOS menu accelerator), `DownAsync`, `UpAsync`, `TypeAsync`, `InsertTextAsync`.
- `Expect.That(screen)`: `ToHaveURLAsync` (web and Electron) and `ToHaveTitleAsync` (web, Electron, and desktop), and `Expect.That(locator).ToHaveClassAsync` (web and Electron; desktop locators are `UNSUPPORTED_CAPABILITY`); upstream's `expect(screen)` and `expect(locator)`.

`context.Metadata` is an `ElectronMetadata` (`Version`, `Chromium`). A desktop target's context is a `WindowContext` with no engine members, and its `Metadata` is a `DesktopMetadata` (`DriverVersion`): quit the app with `App.CloseAsync()` and send keys with `Screen.Keyboard`. `App.OpenAsync(new ElectronAppOpenOptions { LaunchArguments, Env, Cwd })` adds arguments, variables, and a directory of the test's own to one launch (a running app refuses them without `Restart`; the next launch uses the target's defaults). With `ElectronTest`, `Screen` and `App` stay on the first window, and the agent sees windows as tabs. The engine also names each window as a screen
(`first` for the one that loaded) in a call that reads or acts on it without
making it active; `Screen`
stays on the first window while the agent follows the
active one; a screen per window in a test is `((WindowContext)Context.Context!).ScreensAsync()`, and `screen.Members<ElectronScreenMembers>()` reads that window's members. `FullPage` screenshots work, as on the web.

Full reference: docs/get-started/electron.mdx and docs/reference/electron.mdx.

## Done when

- `dotnet test` passes against the app.
- `.gitignore` lists `.e2e/`, or everything under it but `.e2e/cache/` to
  commit replays.
- CI runs the suite on pull requests; see topic `running`.
