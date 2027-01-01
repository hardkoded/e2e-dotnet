# E2E for .NET

Community [.NET](https://dotnet.microsoft.com) port of [e2e](https://github.com/e2e-inc/e2e), the agentic end-to-end testing framework for web, mobile, Electron, and desktop apps, plus HTTP APIs. Describe a goal in natural language, let an agent drive the app, then check the result with locators.

```csharp
using E2E;
using E2E.NUnit;
using NUnit.Framework;

public sealed class BillingTests : E2ETest
{
    [Test]
    public async Task Member_upgrades_to_Pro()
    {
        await Screen.NavigateAsync("/settings/billing");
        await Agent.ActAsync("upgrade the workspace to the Pro plan");
        await Agent.AssertAsync("the invoice preview shows a prorated amount");
        await Expect.That(Screen.GetByRole("status")).ToContainTextAsync("Pro");
    }
}
```

You can use a ChatGPT, GitHub Copilot, OpenCode Console, or SuperGrok subscription without a separate API key. Local models and API keys work too.

When a coding agent sets up or migrates tests, it should keep your chosen or configured provider. If you haven't picked one, it should ask which login to use and wait for your answer before writing config or tests. Asking for locators only skips agent setup.

> This is **not** an official TesterArmy product and is not endorsed by TesterArmy. It reimplements the public testing flow. It does not copy the TypeScript sources. Behavior that is intentionally different is listed in [COMPATIBILITY.md](https://www.hardkoded.com/e2e-dotnet/compatibility/).

Docs and API reference: https://www.hardkoded.com/e2e-dotnet/

## A release gate in CI

A suite that gates a release must give the same result every time it runs on a commit. E2E for .NET can run that suite with no model call:

- Tests written with exact locators and assertions need no model and no key.
- A passing `Agent.ActAsync` step with valid replay checks saves its actions and checks as reviewable YAML files in `.e2e/cache/`; a scaffolded project lists `.e2e/cache/` in `.gitignore`, so remove that line or `git add -f` the recordings. Commit them and CI replays them with no model call.
- With `cache.strict` set, CI replays committed recordings with no model call, and `ActAsync` never calls a model: a step with no recording, an incomplete one, or one that no longer matches the app fails. Without `cache.strict`, a step that no longer matches falls back to the agent, which calls the model. `E2E_NO_CACHE=1` turns the cache off for that run, even over a config that sets `cache.strict`, so steps call the model.
- `Expect.That(locator)` calls no model. With the built-in agent, `Agent.AssertAsync` can reuse recorded checks when the screen hasn't changed and calls the model on misses; `Agent.WaitForAsync` and `Agent.ExtractAsync` call the model on every run.

See [Caching and self-healing](https://www.hardkoded.com/e2e-dotnet/features/caching/) for what replays and when.

## Quick start

1. **Scaffold your test project.** `e2e init` writes the config, a test project with an example test, the agent skill, and the MCP config:

   ```bash
   dotnet tool install --global E2E.Cli
   e2e init
   ```

   Or create an NUnit test project and add the packages by hand:

   ```bash
   dotnet new nunit -n MyApp.E2ETests
   cd MyApp.E2ETests
   dotnet add package E2E
   dotnet add package E2E.NUnit
   dotnet add package NUnit --version 5.0.0   # E2E.NUnit requires NUnit 5
   dotnet add package NUnit3TestAdapter
   ```

   `E2E.NUnit` does not add the test SDK or the NUnit adapter itself; the project needs them (the template above includes them) for `dotnet test` to find its tests. On an existing project that pins NUnit below 5, add `dotnet add package NUnit --version 5.0.0` first, or restore reports `NU1605`. The library targets `net10.0` and `net11.0`. For xUnit v3 or TUnit, follow the [xUnit v3](https://www.hardkoded.com/e2e-dotnet/testing-frameworks/xunit/) or [TUnit](https://www.hardkoded.com/e2e-dotnet/testing-frameworks/tunit/) page; swapping the package name is not enough, because those frameworks need an executable project.

2. **Pick a model.** Sign in once to use a subscription:

   ```bash
   e2e login github-copilot   # or openai, opencode-console, spacexsi
   e2e models github-copilot  # the model ids the plan serves
   ```

   Or use an API key, for example `"provider": "openai", "model": "gpt-4.1-mini"` with `OPENAI_API_KEY` set. See [Authentication](https://www.hardkoded.com/e2e-dotnet/features/signing-in/).

3. **Point at your app.** Name the app in `e2e.config.json`. Start the app before the tests, or declare a [`server()` service](docs-site/src/content/docs/docs/services.mdx) in code to let E2E start and stop it. The `agents.default` entry below is a Copilot example; keep the provider and model you chose in step 2.

   ```json
   {
     "targets": [{ "name": "web", "platform": "web", "app": { "url": "http://localhost:3000" } }],
     "agents": { "default": { "provider": "copilot", "model": "claude-sonnet-5.5" } },
     "cache": { "dir": ".e2e/cache" }
   }
   ```

4. **Write a test and run it.** Derive from `E2ETest` as in the example above, then run `dotnet test`. On a TUnit project with .NET 10 or later, run `dotnet run` instead, or opt into Microsoft.Testing.Platform in `global.json`. The first web run downloads Chromium, so it needs network access; later runs reuse it. Set `E2E_HEADLESS=0` to watch the browser. Check your setup with `e2e doctor`.

To explore an app toward a goal without writing a test file first, run `e2e explore` (see [Explore and bug bash](https://www.hardkoded.com/e2e-dotnet/docs/explore/)).

The [Quickstart](https://www.hardkoded.com/e2e-dotnet/get-started/) has a complete walkthrough, and each platform page ends with a test you can run: [Web](https://www.hardkoded.com/e2e-dotnet/get-started/web/), [Mobile](https://www.hardkoded.com/e2e-dotnet/get-started/mobile/), [.NET MAUI](https://www.hardkoded.com/e2e-dotnet/get-started/maui/), [Windows](https://www.hardkoded.com/e2e-dotnet/get-started/windows/), [macOS](https://www.hardkoded.com/e2e-dotnet/get-started/macos/), and [Electron](https://www.hardkoded.com/e2e-dotnet/get-started/electron/).

## Coding agents (MCP)

`e2e init` installs the e2e skill and registers `e2e mcp` for Claude Code, Cursor, Codex, and other agents. `e2e mcp` gives a coding agent a live session on your app: it sees the screen, acts on it, gets back the test line that repeats each action, and runs your tests in its own shell. To register the server by hand:

```bash
claude mcp add e2e -- e2e mcp
```

```json
{
  "mcpServers": {
    "e2e": { "command": "e2e", "args": ["mcp"] }
  }
}
```

See the [coding agents guide](https://www.hardkoded.com/e2e-dotnet/coding-agents/) for setup and every tool. Prefer a CLI without MCP? `e2e session` drives the same live sessions from the terminal. Three skills build on it:

- `create-verification-skill` writes a project-local verification skill for your app: how to start it, a smoke test, and how to prove each feature.
- `migrate-to-e2e` moves an existing Playwright .NET, Selenium .NET, Appium, Cypress, Detox, Espresso, Maestro, or TesterArmy suite to E2E one slice at a time.
- `desktop-computer-use` lets an agent use a native app on your computer for you.

```bash
npx skills add hardkoded/e2e-dotnet --skill create-verification-skill
```

## Samples

The repository has working examples for every platform and test framework:

- [`samples/E2E.Sample`](https://github.com/hardkoded/e2e-dotnet/tree/main/samples/E2E.Sample) tests Ledger, a small personal finance demo that the config starts on http://localhost:5199. One test uses locators only; one asks the agent to filter the register and judges the result.
- [`samples/E2E.XUnit.V3.Sample`](https://github.com/hardkoded/e2e-dotnet/tree/main/samples/E2E.XUnit.V3.Sample) and [`samples/E2E.TUnit.Sample`](https://github.com/hardkoded/e2e-dotnet/tree/main/samples/E2E.TUnit.Sample) have the same tests for xUnit v3 and TUnit.
- [`samples/TodoMvc`](https://github.com/hardkoded/e2e-dotnet/tree/main/samples/TodoMvc) ports Playwright's TodoMVC example to agent steps.
- [`samples/MobileApp`](https://github.com/hardkoded/e2e-dotnet/tree/main/samples/MobileApp) and [`samples/MobileApp.E2ETests`](https://github.com/hardkoded/e2e-dotnet/tree/main/samples/MobileApp.E2ETests) drive a .NET MAUI app on an iOS simulator or Android emulator.

From a clone of this repository, sign in once and run the main sample:

```bash
dotnet run --project src/E2E.Cli -- login github-copilot
dotnet test samples/E2E.Sample
E2E_HEADLESS=0 dotnet test samples/E2E.Sample   # watch the browser
```

The sample's agent test uses `claude-sonnet-5.5` on a GitHub Copilot plan and is in the `RealModel` category, which CI skips. To use an API key instead, change `agents.default` in `samples/E2E.Sample/e2e.config.json`.

## Packages

| Package | What it does |
| --- | --- |
| `E2E` | The SDK: `Agent`, `Screen`, `Expect`, the replay cache, and `WebEngineAdapter` for Chromium, Firefox, and WebKit through Playwright |
| `E2E.NUnit`, `E2E.XUnit.V3`, `E2E.TUnit` | The `E2ETest` base class for NUnit, xUnit v3, or TUnit |
| `E2E.Mobile`, `E2E.Mobile.NUnit`, `E2E.Mobile.XUnit.V3`, `E2E.Mobile.TUnit` | `MobileEngine` and `MobileAppTest` for iOS simulators and Android emulators |
| `E2E.Mobile.DevFlow` | .NET MAUI apps through the MAUI DevFlow agent (preview) |
| `E2E.Desktop`, `E2E.Desktop.NUnit`, `E2E.Desktop.XUnit.V3`, `E2E.Desktop.TUnit` | `DesktopEngine` and `DesktopTest` for native macOS and Windows apps |
| `E2E.WinApp`, `E2E.WinApp.NUnit`, `E2E.WinApp.XUnit.V3`, `E2E.WinApp.TUnit` | `WinAppEngine` and `WinAppTest` for Windows apps through UI Automation |
| `E2E.Electron`, `E2E.Electron.NUnit`, `E2E.Electron.XUnit.V3`, `E2E.Electron.TUnit` | `ElectronEngine` and `ElectronTest` for Electron apps (experimental): launches an Electron app and drives its windows over CDP |
| `E2E.Cli` | The `e2e` .NET tool: `init`, `login`, `models`, `doctor`, `explore`, `mcp`, `session`, `install`, `cache`, and `guide` |
| `E2E.Kernel`, `E2E.TestMu`, `E2E.Revyl` | Hosted browsers for `WebEngineOptions.Browser` |
| `E2E.TestMu.Mobile`, `E2E.BrowserStack`, `E2E.Revyl.Mobile`, `E2E.Limrun`, `E2E.Argent.Mobile`, `E2E.Expo` | Hosted iOS simulators, Android emulators, and real devices for `MobileOptions.Provider` |
| `E2E.GitHub` | Posts the run as a pull request comment |
| `E2E.Acp` | Runs agent steps and `e2e explore` on Claude Code, Codex, or another coding agent over the Agent Client Protocol |
| `E2E.Decision` | Decision-model executors and the decision test filter |
| `E2E.VideoReview` | Experimental `ToPassVideoReviewAsync`: a model that reads video judges a recorded action against a reference recording |

The mapping from upstream JavaScript packages to these .NET packages, and every deliberate difference, is in [COMPATIBILITY.md](https://www.hardkoded.com/e2e-dotnet/compatibility/).

## Documentation

- [Quickstart](https://www.hardkoded.com/e2e-dotnet/get-started/) and [Core concepts](https://www.hardkoded.com/e2e-dotnet/get-started/core-concepts/)
- [Caching and self-healing](https://www.hardkoded.com/e2e-dotnet/features/caching/), [Debugging a run](https://www.hardkoded.com/e2e-dotnet/features/debugging/), and [Video and screenshots](https://www.hardkoded.com/e2e-dotnet/features/video/)
- [Explore and bug bash](https://www.hardkoded.com/e2e-dotnet/docs/explore/) and [`e2e doctor`](https://www.hardkoded.com/e2e-dotnet/docs/doctor/)
- [Configuration](https://www.hardkoded.com/e2e-dotnet/reference/config/), [Browser engine](https://www.hardkoded.com/e2e-dotnet/reference/web/), [CLI](https://www.hardkoded.com/e2e-dotnet/reference/cli/), and [API reference](https://www.hardkoded.com/e2e-dotnet/api/)
- [Migration guides](https://www.hardkoded.com/e2e-dotnet/migrate/) and [Integrations](https://www.hardkoded.com/e2e-dotnet/integrations/)

## Tests and contributing

```bash
dotnet test E2E.slnx -c Release
```

Most unit tests use `DocumentEngine` and a scripted model. No test needs an API key. The Playwright tests install Chromium on the first launch, so the first run needs network access. See [CONTRIBUTING.md](https://github.com/hardkoded/e2e-dotnet/blob/main/CONTRIBUTING.md) for the build, formatting, and review rules.

## License

Apache License 2.0. Copyright 2026 TesterArmy.
