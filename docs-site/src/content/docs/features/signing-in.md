---
title: Authentication
description: "Sign in to a model plan with e2e login, save a signed-in test session for later tests, or host sessions in your own .NET test runner."
sidebar:
  label: Authentication
---

## Subscriptions

A ChatGPT Plus/Pro, GitHub Copilot, OpenCode Console (Zen and Go), or SuperGrok/X Premium+ plan can serve the agent instead of an API key. Sign in once with the `e2e` tool:

```bash
dotnet tool install --global E2E.Cli
e2e login github-copilot    # or openai, opencode-console, spacexsi
e2e models github-copilot   # the same provider id as the login
```

`spacexai` and `grok` also name the SuperGrok login on `login`, `logout`, and `models`. A login an older release stored under `spacexai` is still read, and stays under that key so that release still finds it.

Then set `"provider": "chatgpt"` (or `copilot`, `opencode-console`, `grok`) with one of those ids, or use `Subscriptions.ChatGpt("gpt-6-luna")` in code. `e2e login openai --device` works without a browser, and `e2e login github-copilot` reuses `gh auth token` (or takes `--client-id` of your own OAuth App, and `--enterprise-url` for GitHub Enterprise). The login is stored in `~/.config/e2e/oauth.json`, the file upstream's `npx e2e login` writes, so a login made with either tool serves both. Expired tokens refresh automatically. If a refreshed login the credentials file cannot save (on a full disk, say), the call fails with the reason, and that process keeps using the login instead of losing it. `E2E_OAUTH_CREDENTIALS` holding that JSON stands in for the file, and `OPENCODE_API_KEY` (a Console service account API key or an OpenCode Go subscription API key) replaces an OpenCode Console login, for the model and for `e2e models opencode-console`. Use API keys in CI.

A Claude Pro or Max plan cannot serve the agent. Anthropic allows that login only in its own apps. To run Claude on a subscription, use GitHub Copilot. Copilot writes model ids with a dot (`claude-sonnet-5.5`), where the Anthropic API uses a dash (`claude-sonnet-5-5`), so take the id from `e2e models github-copilot`:

```json
"agents": { "default": { "provider": "copilot", "model": "claude-sonnet-5.5" } }
```

From a clone of this repo, run the tool with `dotnet run --project src/E2E.Cli -- login github-copilot`.

<a id="saved-sessions" />

## Reuse authenticated sessions

Sign in once, then start other tests signed in. Mark the sign-in test `[E2ESetup("title", Saves = ["admin"])]` instead of `[Test]`. Its body signs in, checks that it worked, and calls `await SaveSessionAsync("admin")` once for each name in `Saves`. Each call is a `session.save` step in the report. Mark a test or a class `[E2ESession("admin")]` to restore that session before the body runs.

```csharp
public sealed class Dashboard : E2ETest
{
    [E2ESetup("authenticate as admin", Saves = ["admin"])]
    public async Task Authenticate()
    {
        var admin = Credentials.User("admin");
        await Screen.NavigateAsync("/login");
        await Screen.GetByLabel("Username").FillAsync(admin.Username);
        await Screen.GetByLabel("Password").FillAsync(admin.Password);
        await Screen.GetByRole("button", "Sign in").TapAsync();
        await Expect.That(Browser).ToHaveURLAsync("/dashboard");
        await SaveSessionAsync("admin");
    }

    [Test]
    [E2ESession("admin")]
    public async Task Opens_the_dashboard_directly()
    {
        await Screen.NavigateAsync("/dashboard");
    }
}
```

- A name saved twice, a name not in `Saves`, or a name in `Saves` the body never saved fails the setup test with `SESSION_CONTRACT`. `SaveSessionAsync` outside a setup test fails the same way. Nothing is saved when the setup test fails.
- A setup test gets an early `[Order]`, so it runs before the other tests of its own fixture. A test that restores a session nobody saved yet runs the setup test that declares it first, once per run, so a dependent can run alone (upstream's runner schedules the setup before its dependents too). The test that needs it runs the setup itself: it builds the setup's class with its parameterless constructor and runs the method in a session of its own, without the class's own `[SetUp]` and `[TearDown]` methods, and the framework then skips that setup test when its turn comes. Exactly one setup test of the test assembly must declare the name: with none, or with two, the restore fails with `SESSION_UNAVAILABLE`. A setup test that fails skips each of its dependents with the cause `setup-failed`, as upstream does. A class-level `[E2ESession]` does not apply to the setup tests of that class.
- `[E2ESessions("reviewer", "author")]` on a test or a class lists the saved sessions the test starts more contexts from, beside the one of `[E2ESession]`. Each name is one a setup test saves, 1 through 128 letters, digits, `_`, `-` or `.`, and each is listed once. The setup tests of every listed session run before the test, as they do for `[E2ESession]`. The closest attribute wins, whole: a method's list replaces its class's, and `[E2ESessions]` with no names lists none. A method of a `[Serial]` class cannot list its own; put the attribute on the serial class, which owns the unit. A setup test takes only the list on its own method. A run of a single test through a session refuses a test that consumes a session, since the setup that saves it does not run there.
- A session a test lists with `[E2ESessions]` is one a context of the test starts from: `await Context.Context!.CreateAsync(new ContextOptions { Name = "reviewer", Session = "reviewer" })` makes a second user with that session restored. `Storage` (a `Blob`) in place of `Session` restores those bytes instead; never both. Without `Session` or `Storage`, browser and Electron contexts start signed out; a mobile context takes another free device from the pool with whatever app data that device holds (pass `Session` or `Storage` to [restore app data](/get-started/mobile/#session-storage) on that device; Electron saves no sessions, so `Session` does not apply there), and desktop targets do not support `CreateAsync`. The report lists its steps under `Name`. See [`CreateAsync`](/reference/context#createasync).
- A restore leaves no page open: call `App.OpenAsync` first. A session holds what the browser keeps (cookies, local storage, IndexedDB), not server state. On a local mobile simulator or emulator it holds the app's persisted data: on iOS the app container, App Groups, preferences, and the simulator-wide keychain (use dedicated test simulators); on Android `/data/data/<package>` for a debuggable build or on a rooted emulator. A mobile target that saves or restores a session needs a reverse-DNS `App.BundleId` already installed on each worker device, and the data a mobile attempt saved or restored is cleared when that attempt ends. See [Session storage](/get-started/mobile/#session-storage). On a device `SaveSessionAsync` stops the app on Android for a consistent snapshot: save at the end of the setup test, or call `App.OpenAsync()` again before further assertions.
- An engine without storage fails `SaveSessionAsync` when it saves, and a restore with `UNSUPPORTED_CAPABILITY`. `WebEngineAdapter` has it, and so does `MobileEngine` on a supported device: a local iOS simulator on macOS, a local Android emulator or device, or a leased device whose `IDeviceProvider.Storage` is set. Physical iOS devices, non-macOS iOS hosts, a remote daemon chosen by `AGENT_DEVICE_DAEMON_BASE_URL`, an attached agent-device session, and a provider without `Storage` cannot save sessions.
- A session lasts one run. It is encrypted with a key held in memory and kept under `.e2e/sessions/<run id>`. Derive an `E2ERunFixture` to delete it when the run ends. The secrets the saving test used are redacted in the tests that restore it.
- NUnit, xUnit v3, and TUnit have the attributes. With TUnit, write `[Test, E2ESetup("title", Saves = ["admin"])]` (the attribute goes beside `[Test]`). The setup test gets the highest execution priority instead of an `[Order]`. TUnit runs tests in parallel, so put `[NotInParallel]` on a class whose setup test must not run twice; the setup also runs without the class's own `[Before(Test)]` and `[After(Test)]` hooks when a dependent runs it. Derive the `E2ERunFixture` in the test project (a public class with a public parameterless constructor) to delete the session when the run ends.

## Hosting sessions in your own runner

`E2EHost` opens isolated per-test sessions for a runner that is not NUnit or xUnit (upstream's `openHost`). It loads the config, starts the target's app command, prepares the engine once, and opens one session at a time.

```csharp
await using var host = await E2EHost.OpenAsync(new OpenHostOptions { Cwd = projectDir });
await using var session = await host.OpenSessionAsync(new OpenSessionOptions { Name = "home screen" });
await session.Fixtures.Screen.NavigateAsync("/");
```

`OpenHostOptions.Config` takes an `E2EConfig` value instead of a file; `EngineFactory` builds the engine of a target, because a config file holds no engine. `session.CloseAsync()` returns the soft assertion, abandoned-step (`STEP_NOT_AWAITED`), timeout (`TEST_TIMEOUT`, when the session's deadline had passed), and cleanup failures; `DisposeAsync` throws them as an `AggregateException`. `session.Steps()` and `OpenSessionOptions.OnStep` report the steps as `E2E.Reports` types.

