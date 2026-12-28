# Contributing

This repo is a community .NET port of [e2e-inc/e2e](https://github.com/e2e-inc/e2e). Prefer the upstream public behavior, described in [COMPATIBILITY.md](COMPATIBILITY.md), over a .NET-only invention. Record intentional differences in that file.

## Layout

| Path | Role |
| --- | --- |
| `src/E2E` | SDK: tests, expect, agent, cache, document engine, Playwright `WebEngine` |
| `src/E2E.Expo` | Expo Simulators, hosted simulators and emulators for `MobileEngine`, packed as `E2E.Expo` |
| `src/E2E.GitHub` | The GitHub pull request comment reporter (`GitHubReporter`), packed as `E2E.GitHub` |
| `src/E2E.Mobile` | Mobile engine: the snapshot model, locators, errors, the agent-device client, the device pool and providers, and the session over agent-device |
| `src/E2E.MobileExperimental` | The experimental managed port of `@e2e-dev/mobile-experimental`: the driver core and the iOS screen reading so far. Not published |
| `src/E2E.Acp` | The ACP step executor (`AcpExecutor`), packed as `E2E.Acp` |
| `src/E2E.Decision` | Decision-model support: the decide call, the step-budget accounting, the decision executor, and the OpenAI Decisions API model, packed as `E2E.Decision` |
| `src/E2E.Kernel` | Kernel hosted browsers for `WebEngineOptions.Browser`, packed as `E2E.Kernel` |
| `src/E2E.Revyl` | Revyl hosted Chrome for `WebEngineOptions.Browser`, packed as `E2E.Revyl`. Upstream's `./web` entry; it does not reference `E2E.Mobile` |
| `src/E2E.Revyl.Mobile` | Revyl hosted devices for `MobileOptions.Provider`, packed as `E2E.Revyl.Mobile`. Upstream's root entry |
| `src/E2E.Limrun` | Limrun hosted simulators and emulators for `MobileEngine`, packed as `E2E.Limrun` |
| `src/E2E.BrowserStack` | BrowserStack App Automate real devices for `MobileEngine`, packed as `E2E.BrowserStack` |
| `src/E2E.TestMu.Mobile` | TestMu AI hosted devices for `MobileOptions.Provider` (`TestMuDevices`, upstream's `testmu()`), packed as `E2E.TestMu.Mobile`. It also holds a .NET-only Appium client for those devices |
| `src/E2E.Mobile.DevFlow` | .NET MAUI apps for `MobileEngine`, driven through the MAUI DevFlow agent inside the app, packed as `E2E.Mobile.DevFlow`. No upstream counterpart |
| `src/E2E.NUnit` | NUnit fixture `E2ETest` |
| `src/E2E.TestMu` | TestMu AI hosted browsers for `WebEngineOptions.Browser`, packed as `E2E.TestMu`. No upstream counterpart |
| `src/E2E.XUnit.V3` | xUnit v3 fixture `E2ETest` |
| `src/E2E.TUnit` | TUnit fixture `E2ETest`. No upstream counterpart |
| `src/E2E.Mobile.TUnit` | `MobileAppTest` for TUnit, packed as `E2E.Mobile.TUnit`. No upstream counterpart |
| `src/E2E.Desktop` | macOS and Windows desktop engine: the port of upstream's `packages/desktop`, with the drivers (the port of its `crates/e2e-desktop-napi` Rust crate) under `MacOs/` and `Win/`, packed as `E2E.Desktop` |
| `src/E2E.Desktop.NUnit` | `DesktopTest` for NUnit, packed as `E2E.Desktop.NUnit`. `E2E.Desktop.XUnit.V3` and `E2E.Desktop.TUnit` are its twins. No upstream counterpart |
| `src/E2E.WinApp.TUnit` | TUnit `WinAppTest`, the twin of `E2E.WinApp.XUnit.V3`. No upstream counterpart |
| `tests/E2E.Tests` | Unit tests. No API key. The Chromium tests install the browser on the first launch |
| `tests/E2E.Cli.Tests` | Tests of the `e2e` tool: the bundled skill, the MCP server, its sessions, and its tools. The server tests start `e2e mcp` as a child process, open a session on a fixture app in Chromium, and talk to it over stdio. No API key |
| `tests/E2E.Expo.Tests` | Unit tests of `src/E2E.Expo`, with a fake Expo service. No device, no API key. The tests that evaluate a dynamic app config run a stand-in `expo` with `node`, so they need Node on the path |
| `tests/E2E.GitHub.Tests` | Unit tests of `src/E2E.GitHub`, with a fake GitHub REST API. No token, no network. Ported from upstream's `packages/github/tests` |
| `tests/E2E.Decision.Tests` | Tests of `src/E2E.Decision`. Ported from upstream's `packages/decision/tests`, plus .NET-only tests of the decide call and the OpenAI model. No network, no API key |
| `tests/E2E.Acp.Tests` | Tests of `src/E2E.Acp` against a scripted fake ACP agent (`tests/E2E.Acp.Tests.Agent`, a console app). No network, no API key. The preset tests start the fake agent through a Node script, so they need Node on the `PATH`. Ported from upstream's `packages/acp/tests`, plus .NET-only tests of the JSON-RPC and MCP pieces |
| `tests/E2E.Kernel.Tests` | Unit tests of `src/E2E.Kernel`, with a fake Kernel REST API. No browser, no API key. Ported from upstream's `packages/kernel/tests`, plus a few tests of the REST requests that are .NET-only |
| `tests/E2E.Revyl.Tests` | Unit tests of `src/E2E.Revyl`, with a scripted Revyl API. No browser, no API key. Ported from upstream's `packages/revyl/tests/unit/web.test.ts` |
| `tests/E2E.Revyl.Mobile.Tests` | Unit tests of `src/E2E.Revyl.Mobile`. Ported from upstream's `revyl.test.ts`, `entries.test.ts`, and `plugin.test.ts` (the last needs Node and the npm registry) |
| `tests/E2E.BrowserStack.Tests` | Unit tests of `src/E2E.BrowserStack`, with a fake App Automate API and fake leases. No device, no account. The live test is skipped without `BROWSERSTACK_*` variables |
| `tests/E2E.Limrun.Tests` | Unit tests of `src/E2E.Limrun`, with a fake Limrun API and a scripted device client. No device, no API key |
| `tests/E2E.TestMu.Mobile.Tests` | Unit tests of `src/E2E.TestMu.Mobile`. `Testmu/`, `Recording/`, `Entries/`, and `Plugin/` port upstream's `testmu.test.ts`, `recording.test.ts`, `entries.test.ts`, and `plugin.test.ts` (the last needs Node and the npm registry); the Appium client's tests use a fake hub. No device, no account, no key |
| `tests/E2E.Mobile.DevFlow.Tests` | Unit tests of `src/E2E.Mobile.DevFlow`, with a fake DevFlow agent and broker. No device, no app |
| `tests/E2E.TestMu.Tests` | Unit tests of `src/E2E.TestMu`: the endpoint, the capabilities, and the credentials. No API key. One live test attaches to the real grid and is skipped unless `LT_USERNAME` and `LT_ACCESS_KEY` are set. All are .NET-only |
| `tests/E2E.Desktop.Tests` | Unit tests of `src/E2E.Desktop`, with snapshots captured from a real macOS app and a scripted driver whose launches start real stand-in processes. No Mac, no Windows desktop, no API key. Ported from upstream's `packages/desktop/tests`. The tests that need a Mac are skipped elsewhere |
| `tests/E2E.Mobile.Tests` | Unit tests of `src/E2E.Mobile`, with snapshots captured from a real iOS simulator and Android emulator, and a scripted agent-device client. No device, no API key |
| `tests/E2E.MobileExperimental.Tests` | Unit tests of `src/E2E.MobileExperimental`, with fake backends. No device |
| `tests/E2E.Agent.Tests` | Agent tests against a real model, ported from upstream's `apps/testbed/tests-agent`. They serve upstream's playground pages on a loopback port. All are in the `RealModel` category and need a GitHub Copilot login |
| `skills/e2e-dotnet` | The agent skill bundled in `E2E.Cli` and printed by `e2e guide` |
| `samples/AcpSample` | Tests that run the TodoMVC demo on Claude Code or Codex through `E2E.Acp`, the live check for its presets. All are in the `AcpAgent` category, not `RealModel`, and need Node, `npm install` in the folder, and your Claude or Codex login. CI skips them. Run them by hand with `--filter "TestCategory=AcpAgent"`. The project builds in `E2E.slnx` |
| `skills/create-verification-skill` | A generator skill for consumers that writes a project-local `verify-<app>` skill. Not bundled. Its example, `references/example/verify-todomvc`, names `samples/TodoMvc` tests and locators: update it when they change |
| `skills/migrate-to-e2e` | A skill for consumers that moves an existing suite to e2e one slice at a time. Not bundled. It reads the `e2e-dotnet` skill's topics: update it when a topic it names is renamed |
| `skills/desktop-computer-use` | A consumer skill that operates a desktop app on the user's computer over `e2e mcp` with no project, one reference file per OS. Not bundled and not read by `e2e guide`; update it when the desktop engines' naming, options, or limits change |
| `samples/E2E.Sample` | NUnit tests of the local Ledger demo (`site/server.cs`). The agent test needs a GitHub Copilot login (`dotnet run --project src/E2E.Cli -- login github-copilot`) |
| `samples/E2E.XUnit.V3.Sample` | The `samples/E2E.Sample` tests, written for xUnit v3 |
| `samples/E2E.TUnit.Sample` | The `samples/E2E.Sample` tests, written for TUnit |
| `samples/DesktopCalculator` | Tests that drive the macOS Calculator with `DesktopEngine`. They need a Mac with Accessibility permission and skip elsewhere; the agent test is `RealModel`. The project builds in `E2E.slnx` |
| `samples/MobileApp` | A small .NET MAUI app (iOS and Android) for the mobile sample. It is not in `E2E.slnx`: building it needs the MAUI workload, and CI has none. Build it with `dotnet build samples/MobileApp -f net11.0-ios -r iossimulator-arm64` |
| `samples/MobileApp.E2ETests` | Tests that drive `samples/MobileApp` on a simulator or emulator with `MobileEngine`. All are `RealModel` and `Device`, and need a device and Node 22.12 or newer. Leave them out of a local real-model run with `--filter "TestCategory=RealModel&TestCategory!=Device"`. The project builds in `E2E.slnx` |

## Development

Requires the .NET 10 SDK or newer (`global.json` rolls forward to the newest installed SDK). It builds the libraries for `net10.0` and `net11.0`; the `net11.0` target needs the .NET 11 SDK, so pass `-p:TargetFrameworks=net10.0` when you only have SDK 10.

```bash
dotnet restore
dotnet build
dotnet test
```

`WebEngine` installs the Chromium build that Playwright expects on its first launch in a process. So the Chromium tests in `tests/E2E.Tests` need network access the first time, and fail if the install fails. `E2E_SKIP_BROWSER_INSTALL=1` skips the install.

CI does not run the Electron integration tests (`tests/E2E.Electron.Tests`, `TestCategory=RealModel`; they call no model). Run them after a change to `src/E2E.Electron` or to the shared DOM reads. They need an Electron package, named by `ELECTRON_TEST_ROOT` or found in a `node_modules` above the test binaries (`npm i electron`). On headless Linux, raise the X client limit, or a full run ends in `Maximum number of clients reached`:

```bash
ELECTRON_TEST_ROOT=/path/with/node_modules xvfb-run -a -s "-maxclients 2048" dotnet test tests/E2E.Electron.Tests -p:TargetFrameworks=net10.0
```

A test that fails with `the app opened no window` and `inotify_init() failed: Too many open files` in the app's stderr ran out of the machine's inotify instances (`fs.inotify.max_user_instances`).

Style is enforced at build time through `.editorconfig` and `Directory.Build.props` (`EnforceCodeStyleInBuild`, `TreatWarningsAsErrors`). C# files use the Apache file header.

[CSharpier](https://csharpier.com/) formats C# and the MSBuild files. It is a local tool in `dotnet-tools.json`, with its settings in `.csharpierrc.json`. Run `dotnet csharpier format .` before you commit. CI runs `dotnet csharpier check .` and fails on unformatted files. `dotnet format` in CI checks only code style and analyzers, because CSharpier owns the whitespace.

A [Husky.Net](https://alirezanet.github.io/Husky.Net/) `pre-push` hook runs `dotnet csharpier check .` and stops the push if a file is not formatted. The hook installs itself: restoring or building `src/E2E` runs `dotnet tool restore` and `dotnet husky install`. This step is skipped in CI (`CI=true`), outside a git checkout, and when `HUSKY=0` is set. To install the hook by hand, run `dotnet tool restore` and then `dotnet husky install`.

The commit that first formatted the codebase is listed in `.git-blame-ignore-revs`. Run `git config blame.ignoreRevsFile .git-blame-ignore-revs` once so `git blame` skips it. GitHub skips it already.

Do not commit API keys.

## Documentation

The site in `docs-site/` is [Astro Starlight](https://starlight.astro.build/). Guides for Get started and Examples are Markdown in `docs-site/src/content/docs/`. The Guide, Compatibility, and Contributing pages are this repository's `README.md`, `COMPATIBILITY.md`, and `CONTRIBUTING.md`, copied when the site starts or builds.

Preview:

```bash
cd docs-site
npm install
npm run dev
```

The dev server is at http://localhost:4321/e2e-dotnet/ . `npm run build` then `npm run preview` serves the production build, including search.

The API reference is generated from the XML docs of `E2E`, `E2E.NUnit`, `E2E.XUnit.V3`, `E2E.TUnit`, and the other projects listed in `docs-site/docfx.json`, `E2E.Mobile` among them. After a public API change, regenerate it and commit the pages:

```bash
cd docs-site
npm run api
```

That needs the .NET 11 SDK. It runs DocFX metadata, then writes Markdown into `docs-site/src/content/docs/api/`. With only the .NET 10 SDK, `npm run api` fails with `NETSDK1045`, because DocFX restores every target framework. For the run, set `TargetFrameworks` to `net10.0` in `src/Directory.Build.props`, and do not commit that change.

`.github/workflows/docs.yml` builds and checks the site on pull requests and on pushes to `main`. It does not deploy. GitHub Pages is retired. Vercel hosts https://www.hardkoded.com/e2e-dotnet/ and publishes it on push to `main`.

## Release

Push a version tag such as `v0.1.0` (previews use `v0.1.0-preview.1`). `.github/workflows/publish.yml` packs `E2E`, `E2E.NUnit`, `E2E.XUnit.V3`, `E2E.TUnit`, `E2E.Cli`, `E2E.Mobile`, `E2E.Mobile.DevFlow`, `E2E.Mobile.NUnit`, `E2E.Mobile.XUnit.V3`, `E2E.Mobile.TUnit`, `E2E.Limrun`, `E2E.BrowserStack`, `E2E.Expo`, `E2E.GitHub`, `E2E.TestMu`, `E2E.Kernel`, `E2E.Revyl`, `E2E.Revyl.Mobile`, `E2E.TestMu.Mobile`, `E2E.Acp`, and `E2E.Decision`, and pushes them to nuget.org with trusted publishing. The workflow runs no tests, so run the test projects before you push the tag. The policy is repository owner `hardkoded`, repository `e2e-dotnet`, workflow file `publish.yml`. The workflow has to be on the default branch before the tag is pushed.

Docs are not published by the tag. Vercel publishes them on push to `main`. See [Documentation](#documentation).
