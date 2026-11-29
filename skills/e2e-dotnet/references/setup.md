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
(`--engine`, `--gateway`, `--endpoint`, `--skills`, `--mcp`, `--ci`,
`--framework xunit|tunit` (NUnit is the default), `--install`, `--example
<name>`); `e2e init --help` lists the values. `--engine`, `--gateway`, and
`--endpoint` apply to a new config only. Init leaves an existing config
alone, refreshes the skill and MCP entries on a re-run, and never writes
through a symlink. A subscription gateway needs its sign-in before the first
run (`e2e login <provider>`).

- In a directory with a `.csproj`, init adds only the package references that
  project lacks, keeping its framework. `--install` runs `dotnet restore`;
  without it, `dotnet test` restores.
- The closing line says `dotnet run` for TUnit and `dotnet test` for the
  others: on .NET SDK 10 and later `dotnet test` refuses a TUnit project
  unless `global.json` opts into the Microsoft.Testing.Platform runner.
- In a new config with the web engine, init reads the `package.json` nearest
  above the test project. With `next` in `dependencies` or `devDependencies`
  and a `dev` script, the web target gets `app.url` `http://localhost:<port>`
  and an `app.command` that runs `dev` with `reuseExisting: true`, and init
  prints both. Without a `dev` script, or with a port it cannot read as a
  fixed number, the target keeps the default URL and init warns. The JSON
  config cannot read `CI`, so the target runs `dev` in CI too; serve `next
  start` there with a code config (`docs/frameworks/nextjs.mdx`).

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
| OpenCode Console (Zen and Go) | `opencode-console` | `e2e login opencode-console`, or `OPENCODE_API_KEY` |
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
  `actionTimeout` 30000, `assertionTimeout` 5000, `retries` 0. Every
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
  `video` mode on a target is required of its engine (`UNSUPPORTED_ARTIFACT`
  when it cannot record); one at the root or in `E2E_VIDEO` skips an engine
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

Full reference: docs/api/E2E/E2EConfig.md, docs/get-started/core-concepts.md.

## The app under test

The target declares the app's `url`. `App.OpenAsync(path)` resolves a path
against it. Without a URL, `App.OpenAsync` takes absolute URLs only on a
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

Full reference: docs/api/E2E/CommandConfig.md, docs/reference/errors.mdx.

### The web engine

`WebEngine` takes `WebEngineOptions`. Override `CreateEngine()` to set them:

```csharp
protected override IEngine CreateEngine() => new WebEngine(new WebEngineOptions
{
    Locale = "de-DE",
    TimezoneId = "Europe/Berlin",
});
```

- `BrowserName` (`Chromium` default, `Firefox`, `Webkit`) picks the browser.
  Two browsers on one app are two targets, each with its own `WebEngine`.
  Upstream's single `browser` option is a name or a provider; the port splits
  it into `BrowserName` and `Browser`. `Connect` and `Browser` attach over
  CDP, so they need Chromium.
- `Headless` is on unless `E2E_HEADLESS` is `0` or `false`. `Viewport` is 1280
  by 720 by default; `null` follows the browser window.
- `Headers` go only to requests that start at the app's origin or one in
  `CredentialOrigins`, and turn the browser HTTP cache off. `BasicAuth` answers
  a `401` from the same origins. `Locale` and an `accept-language` header
  together are `INVALID_CONFIG`.
- `Connect` with `ReconnectEndpoint` rides one persistent context and does not
  take `Headers`, `BasicAuth`, `UserAgent`, `Locale`, or `TimezoneId`
  (`INVALID_CONFIG`), or `App.ClearStateAsync`. After a reconnect, observe
  again before acting on an observed node: a stale ref is a retryable
  `NODE_STALE`.
- `Browser` takes an `IBrowserProvider` that leases a hosted Chromium and
  releases it when its scope ends; it excludes `Connect`. Read a provider's
  token from `request.Env`, not the process environment. A test fixture needs
  no runner: an engine that was never `Init`ed leases for its one attempt.
- To test without a browser or model, override `CreateEngine()` to return a
  `DocumentEngine`, and `CreateModel()` to return a scripted `IAgentModel`.

Hosted browsers the port ships (the tokens go in the environment that starts
the tests; none of these calls was checked against a live account):

- Kernel: add `E2E.Kernel`, set `Browser = new KernelProvider()` with
  `Viewport = null`, and `KERNEL_API_KEY`. Each worker slot gets its own
  browser; `new KernelOptions { Scope = BrowserProviderScope.Attempt }`
  leases one per attempt instead, with the limits of `ReconnectEndpoint`.
  `KernelOptions` takes Kernel's create-browser body (`Stealth`, `Headless`,
  `Gpu`, `TimeoutSeconds` default 600, `Profile`, `ProxyId`, `Viewport`,
  `Tags`, `Extra`), plus `Replay` (the default for an attempt that records
  video; `false` keeps the screencast) and `ReplayParams`. A sweep at the end
  of the run deletes the browsers a dead worker left.
- TestMu AI grid: add `E2E.TestMu`, set `Browser = new TestMuBrowsers()` with
  `Viewport = null`, and `LT_USERNAME` and `LT_ACCESS_KEY` (or
  `TESTMU_USERNAME` and `TESTMU_ACCESS_KEY`). `TestMuBrowsersOptions` sets
  `BrowserName` (a Chromium browser), `BrowserVersion`, `Platform` (default
  `Windows 11`), `Build`, `Video`, `Network`, `Console`, `TunnelName`,
  `GeoLocation`, and `Capabilities`; a `Capabilities` entry named
  `LT:Options`, `browserName`, `user`, `accessKey`, or `name` throws
  `ConfigurationException`. The engine connects with Playwright's own
  protocol (`BrowserLease.Protocol` is `Playwright`), not CDP, and the
  dashboard shows the sessions without a Passed or Failed mark.
- Revyl: `docs/integrations/revyl.mdx`.

Full reference: docs/api/E2E.Engine/WebEngineOptions.md, docs/features/browser.md, docs/get-started/web.mdx.

### Reporters

`reporters` in `e2e.config.json` lists `E2E.Reports.Reporter` types (public
constructor with no parameters), run in config order:
`"reporters": ["MyApp.Tests.UploadReporter, MyApp.Tests"]`. An entry is a type
name or `{ "type": "...", "options": { ... } }`; `options` reach the reporter
only if it implements `IConfigurableReporter`. A type that cannot be resolved
is one stderr line naming it; the other reporters still run and the outcome
is unchanged. The file is committed: put no token in `options`. A reporter
built in code is added with `E2EConfig.WithReporter(reporter)`.

Reporters run only with the run fixture above (`E2ERunFixture`), after the
last test. `ctrf` is the built-in `CtrfReporter` (`ctrf.json` beside
`report.json`). To post a pull request comment from GitHub Actions, add the
`E2E.GitHub` package and list `"E2E.GitHub.GitHubReporter, E2E.GitHub"`; the
step needs `GITHUB_TOKEN` in its `env` and the job needs `permissions:
pull-requests: write`. `E2E_GITHUB_KEY` (.NET-only) or `"options": { "key":
"chromium" }` tells matrix jobs apart.

Full reference: docs/docs/index.mdx, docs/integrations/github.mdx, docs/api/E2E.Reports/Reporter.md.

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

Full reference: docs/reference/environment.mdx.

## App identity and environment

`app.identity` is the stable name that keys the replay cache. Unset, it is, for an
HTTP(S) `url`, its origin and base path as declared (a port-`0` URL keeps the
`:0`, so the port changing every run never misses the cache); for a `file:`
`url`, the file's URL; with no `url`, `app.bundleId`, else `app.appPath`.
Declare it when the origin changes per deploy (a PR preview), so the preview
shares the entries of the app it deploys; different apps need different
identities. `app.environment` is `test`, `staging`, or `production` and always
joins the cache key. Declaring an identity or environment for an app that had
none misses the entries recorded before: the next run records them again.

```json
{ "targets": [{ "platform": "web", "app": { "url": "https://pr-12.preview.example.dev", "identity": "shop", "environment": "staging" } }] }
```

Full reference: docs/api/E2E/AppConfig.md.

## Browser permissions

Headless Chromium refuses a permission the target does not grant, so
`navigator.clipboard.writeText` fails even after a click. A web target's
`app.permissions` grants it to every page of every attempt:

```json
{ "targets": [{ "platform": "web", "app": { "url": "http://localhost:3000", "permissions": { "clipboard-read": "grant", "clipboard-write": "grant" } } }] }
```

A web target takes `grant` only; `deny` and `reset` are `INVALID_CONFIG`
(leave the permission out instead). The names are Playwright's, and each
browser grants its own set; an unknown one is `INVALID_CONFIG`. A browser
provider or `Connect` takes Chromium's names. A fixture overrides
`Permissions` to change them in code. `WebEngine.ValidateApp(app,
targetName)` is an explicit check: config loading does not run it.

Full reference: docs/get-started/web.mdx ("Granting browser permissions", with the name lists).

## Mobile targets

iOS and Android are driven by `MobileEngine` in the `E2E.Mobile` project.
Install `E2E.Mobile.NUnit`, `E2E.Mobile.XUnit.V3`, or `E2E.Mobile.TUnit`,
declare the app as `"targets": [{ "platform": "ios", "app": { "bundleId":
"...", "appPath": "..." } }]`, and derive from its `MobileAppTest`. It needs
Node 22.12 or newer, and a simulator or emulator that no other
agent-device session holds (agent-device boots a shut-down one when none is
booted). For device selection, `Device.UnstableRaw`,
hosted Limrun devices, and known limits, read [mobile.md](mobile.md).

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
through the macOS Accessibility API. Install `E2E.Desktop.NUnit`,
`E2E.Desktop.XUnit.V3`, or `E2E.Desktop.TUnit`, declare the app as `"targets":
[{ "platform": "macos", "app": { "appPath": "build/MyApp.app" } }]`
(`bundleId` names an installed app instead), and derive from its
`DesktopTest`. It runs on macOS only, and the app that starts the tests needs
the Accessibility permission (and Screen Recording, for screenshots). For the
`Desktop` fixture, the options, and known limits, read [macos.md](macos.md).

Full reference: docs/get-started/macos.mdx.

## Done when

- `dotnet test` passes against the app.
- `.gitignore` lists `.e2e/`, or everything under it but `.e2e/cache/` to
  commit replays.
- CI runs the suite on pull requests; see topic `running`.
