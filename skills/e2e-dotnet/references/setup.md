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
- BiDi targets
- Done when

## Requirements

- The .NET 10 or 11 SDK. The packages target `net10.0` and `net11.0`.
- NUnit or xUnit v3 (or TUnit). xUnit v2 is not supported.
- Chromium, or the browser `WebEngineOptions.BrowserName` names (Firefox or
  WebKit). The first `WebEngine` launch in a test run installs the build it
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
`--endpoint`, and `--model` apply to a new config only. The gateway question also reads `providers.json` from `main` of hardkoded/e2e-dotnet, so a provider added there is offered without a release; offline it offers the shipped list, and `--gateway` takes shipped ids only. Without `--model`, the wizard lists the models Vercel AI Gateway or OpenRouter serves for agent steps, in a searchable picker; offline it writes the gateway's default. `--engine electron` scaffolds an `electron` target (`app.appPath: "."`, which you point at your app) and an `ElectronTest` example; `--ci` writes no job for it, since an Electron app needs a display (`xvfb-run` on Linux). Init leaves an existing config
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
  target gets `app.url` and an `app.command` that runs `dev`; init prints both,
  or warns and keeps the default URL when it cannot read a fixed port. The
  JSON config cannot read `CI`, so serve `next start` in CI with a code config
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

`e2e doctor` checks the setup without starting anything. It exits 2 when a
check failed, and `--check-model` calls each model once to prove it answers.
`e2e install` is upstream's `e2e-web install`; an unknown option or browser
exits 2.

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
- Logins live in `~/.config/e2e/oauth.json`, the file upstream's `npx e2e
  login` writes, so a login made with either tool serves both.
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
  `windows`, or `macos`), and `app`. A web `app` takes `url`, `command`, and
  `readyUrl`; a device or Windows target takes `appPath` and `bundleId`; any
  target takes `identity` and `environment`; a device target takes
  `linkBase`; `launchArguments` and `permissions` as the platform allows. A
  URL without a scheme gets `https://` (`http://` for localhost); plain HTTP
  is allowed on loopback hosts only, and userinfo, a query, or a fragment is
  `INVALID_APP_URL`.
- Defaults worth knowing: `timeout` 120000 per test, `launchTimeout` 60000,
  `actionTimeout` 30000, `expect.timeout` 5000 (older spelling
  `assertionTimeout`), `retries` 0. Every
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

### Let the config start the app

Prefer `app.command` to a hand-started dev server: self-contained locally
and in CI.

```json
{
  "targets": [{
    "platform": "web",
    "app": {
      "url": "http://127.0.0.1:3000",
      "command": {
        "executable": "pnpm",
        "args": ["dev"],
        "env": { "PORT": "3000" },
        "startupTimeout": 120000,
        "log": ".e2e/logs/app.log"
      }
    }
  }]
}
```

- The first test (or `e2e explore`, or `e2e mcp` session) that needs the app
  spawns `command`, polls `readyUrl` (default `url`) for a 200 to 499 status
  within `startupTimeout` (default 60 s), and the later ones share it. Never
  ready is `APP_UNREACHABLE`, and the test fails before the session opens.
- The port has no runner, so the tests of a process hold the app until the
  run ends. Add the run fixture to stop it then: in NUnit, a `[SetUpFixture]`
  outside any namespace, `public sealed class AppCommands : E2ERunFixture;`
  (`E2E.NUnit`); in xUnit v3, `[assembly:
  AssemblyFixture(typeof(E2E.XUnit.V3.E2ERunFixture))]`; in TUnit, a public
  class with a public parameterless constructor, `public sealed class
  AppCommands : E2ERunFixture;` (`E2E.TUnit`), which a test-session hook finds
  by reflection. Two processes, such as `dotnet test` and `e2e mcp`, still
  start one app each: give a shared app a fixed port and `reuseExisting`
  (CI ignores `reuseExisting`, so a second process there gets
  `APP_ALREADY_RUNNING`: start the app outside both and use `url` alone).
- `executable` is started directly, never through a shell, and each `args`
  entry is passed as it is: name the server itself, not a wrapper script, and
  on Windows `pnpm.cmd` is not `pnpm`.
- The child gets only `PATH`, `HOME`, the temp-directory variables,
  `SystemRoot` and `COMSPEC`, and `command.env`. Pass the rest through `env`,
  or name host variables in `inheritEnv` (`["DATABASE_URL", "STRIPE_*"]`).
  Model keys and `E2E_USER_*` values are never inherited unless a name or
  prefix matches them.
- Output is discarded unless `log` names a file inside the config's directory,
  such as `.e2e/logs/app.log`; without it a server dying on boot is invisible.
- A `url` answering before the spawn is `APP_ALREADY_RUNNING`;
  `command.reuseExisting: true` attaches to a running dev server (CI ignores
  it).
- `"url": "http://127.0.0.1:0"` (or `[::1]:0`, never `localhost:0`) takes a
  free port; the command receives it as `{port}` in `args`, `env`, and
  `readyUrl`. A fixture's `BaseUrl` and `App.OpenAsync` use the port the app
  was started on.

For an app started elsewhere, point `app.url` at it and start it before
`dotnet test`.

Full reference: docs/reference/errors.mdx.

### The web engine

`WebEngine` takes `WebEngineOptions`. Override `CreateEngine()` to set them:

```csharp
protected override IEngine CreateEngine() => new WebEngine(new WebEngineOptions
{
    Locale = "de-DE",
    TimezoneId = "Europe/Berlin",
});
```

Override `CreateEngineHandle()` instead to supply an `EngineHandle`, served as it is.

`BrowserName` picks the browser, `Headless` follows `E2E_HEADLESS`, and
`Headers`, `BasicAuth`, `Connect`, and `Browser` have their own rules
(docs/reference/web.mdx, "WebEngine options"). To test without a browser or
model, override `CreateEngineHandle()` to return `DocumentEngine.Create(world)` and `CreateModel()`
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
`read-only` cache). The `E2E_AGENT_DEVICE_POOL_*` and `E2E_WEB_BROWSERS_*`
variables are internal: never set them by hand.

## App identity and environment

`app.identity` is the stable name that keys the replay cache; `app.environment`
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

Raising `TransitionMilliseconds` gives moving controls longer to settle.
Within one `Screen.ScrollUntilVisibleAsync` call, repeat swipes cap that wait
at 500 ms. The first swipe and later taps keep the configured budget.

Full reference: docs/get-started/mobile.mdx.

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
`DesktopContext`, the options, and known limits, read [macos.md](macos.md).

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
empties it and leaves the app closed until the next `App.OpenAsync()`. An Electron target's context is an `ElectronContext` (`E2E.Electron`): the members below are flat on it (`context.LaunchAsync`, `context.EvaluateAsync`, each a `context.<method>` step) except the window calls and `Locator`, which `ScreensAsync`, `WaitForScreenAsync` and `screen.Members<ElectronScreenMembers>().Locator` replace, and `context.Metadata` is `ElectronMetadata` (`Version`, `Chromium`). A desktop target's context is a `DesktopContext` with `CloseAppAsync` and `Keyboard` flat on it and `DesktopMetadata(DriverVersion)`. `ElectronContext` holds `UserDataDir`, `LaunchAsync`,
`EvaluateAsync` (main-process JavaScript), `WaitForDownloadAsync`, `OnDialogAsync`,
`Keyboard`, `Menu`, `Mouse`, and `WaitForUrlAsync`;
`ElectronContext.Expect` has `ToHaveUrlAsync`, `ToHaveTitleAsync`, and
`ToHaveClassAsync`. With `ElectronTest`, `Screen` and `App` stay on the first window, and the agent sees windows as tabs. The engine also names each window as a screen
(`first` for the one that loaded) in a call that reads or acts on it without
making it active; `Screen`
stays on the first window while the context's calls and the agent follow the
active one; a screen per window in a test is `((WindowContext)Context.Context!).ScreensAsync()`, and `screen.Members<ElectronScreenMembers>()` reads its `UrlAsync`, `Locator`, and `EvaluateAsync`. `FullPage` screenshots work, as on the web.

Full reference: docs/get-started/electron.mdx and docs/reference/electron.mdx.

## BiDi targets

`BidiEngine` in the `E2E.Bidi` project drives Chromium or Firefox over the W3C
WebDriver BiDi protocol, with no Playwright, chromedriver or geckodriver. Install
`E2E.Bidi.NUnit`, `E2E.Bidi.XUnit.V3`, or `E2E.Bidi.TUnit`, declare the app as
`"targets": [{ "platform": "web", "app": { "url": "http://localhost:3000" } }]`,
and derive from its `BidiTest`. Tests use the same `Screen`, `Expect` and agent
APIs as the web engine. **BiDi support is experimental**: it covers fewer
browser features than the web engine, and its options and behavior can change
in any release, so pin the package to an exact version. For production suites
use the web engine.

The engine downloads its pinned browser build (Chrome for Testing or Firefox)
the first time a run needs it, checks the SHA-256, and caches it per user, or in
`E2E_BIDI_BROWSERS_PATH`. `e2e doctor` says whether it is installed. Chromium
speaks BiDi through the chromium-bidi mapper, which the engine runs in a Node
child process, so `node` and `npm` must be on the `PATH` once. Firefox speaks it
natively. On Windows Mozilla ships Firefox as an installer only, so install it
and set `BidiOptions.ExecutablePath`. A headless Chromium run uses
`chrome-headless-shell`; `--headed` uses full Chrome.

`BidiTest.CreateBidiOptions()` returns the `BidiOptions` (`BidiEngine.Create(options)`
makes the engine for a host):

| `BidiOptions` | Type | Default |
| --- | --- | --- |
| `Browser` | `E2E.Bidi.Install.BrowserName?` (`Chromium`, `Firefox`). Alias it: `using BrowserName = E2E.Bidi.Install.BrowserName;`, or it clashes with `E2E.Engine.BrowserName` | `Chromium` |
| `ExecutablePath` | `string?`, absolute or from the project root | the pinned build |
| `Args` | `IReadOnlyList<string>?`, extra browser arguments | none |
| `Viewport` | `ViewportSize?`, CSS pixels | 1280 by 720 |
| `TestIdAttribute` | `string?`, what `GetByTestId` reads | `data-testid` |
| `Settle`, `SettleMilliseconds` | `bool`, `int?`, ms to wait after an agent action | `true`, `100` |

`Args` cannot set the profile, the debugging endpoint or headless mode: the
engine owns those, and a bad option throws `INVALID_CONFIG`. A failed launch is
`BROWSER_LAUNCH_FAILED`. Each attempt gets its own user context, so it starts
with no cookies, storage or tabs of another test. The test's context is a
`BidiContext`, and the browser's members are flat on it: `GotoAsync`,
`ReloadAsync`, `BackAsync`, `ForwardAsync`, `UrlAsync`, `TitleAsync`,
`WaitForUrlAsync`, `EvaluateAsync`, `CookiesAsync`, `SetCookiesAsync`,
`ClearCookiesAsync`, `OnDialogAsync`, `SetViewportAsync`, `Keyboard`
(`PressAsync`, `DownAsync`, `UpAsync`, `TypeAsync`), `Mouse` (`MoveAsync`,
`WheelAsync`, `DownAsync`, `UpAsync`), and `Metadata` (`BidiMetadata`: `Browser`,
`Version`). `BidiContext.Expect` has `ToHaveUrlAsync`, `ToHaveTitleAsync` and
`ToHaveClassAsync`. Each tab is a screen: `ScreensAsync`, `WaitForScreenAsync`,
`NewScreenAsync` and `CreateAsync` (a second user) work as on the web engine, and
`screen.Members<BidiScreenMembers>()` has `UrlAsync`, `GotoAsync`, `EvaluateAsync`,
`Locator` and `FrameLocator`. Sessions work: a saved session keeps the user
context's cookies and each open origin's `localStorage`.

Not supported yet: network interception (`route`), the clock, video and
downloads; `app.permissions`, `app.basicAuth`, emulation (geolocation, locale,
color scheme) and hosted browser providers; an HTML drag starts in the page, so
its drag events are not trusted. On Firefox, `<input type="month">` and
`type="week"` are plain text fields, the tap after one that opens a `<select>`
only closes its list, and a key pressed with Alt held still types its character.

Full reference: docs/get-started/bidi.mdx.

## Done when

- `dotnet test` passes against the app.
- `.gitignore` lists `.e2e/`, or everything under it but `.e2e/cache/` to
  commit replays.
- CI runs the suite on pull requests; see topic `running`.
