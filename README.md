# E2E for .NET

Community [.NET](https://dotnet.microsoft.com) port of [e2e](https://github.com/e2e-inc/e2e), the agentic end-to-end testing framework. Describe a goal in natural language, let an agent drive the app, then check the result with locators.

This is **not** an official TesterArmy product and is not endorsed by TesterArmy. It reimplements the public testing flow. It does not copy the TypeScript sources. Behavior that is intentionally different is listed in [COMPATIBILITY.md](COMPATIBILITY.md).

License: Apache License 2.0. Copyright 2026 TesterArmy.

Docs and API reference: https://www.hardkoded.com/e2e-dotnet/

## Install

```bash
dotnet add package E2E
dotnet add package E2E.NUnit   # or E2E.XUnit.V3 for xUnit v3, or E2E.TUnit for TUnit
```

The library targets `net10.0` and `net11.0` and includes `WebEngine`, which drives Chromium, Firefox, or WebKit through [Microsoft.Playwright](https://playwright.dev/dotnet/); `WebEngineOptions.BrowserName` picks one, and Chromium is the default. `Connect` and a `Browser` provider attach over CDP, so they need Chromium. The first `WebEngine` launch in a process installs the browser it launches, so the first run needs network access. A headless Chromium run installs only the headless shell, the build it launches; Firefox and WebKit have one build. When that build is already installed, the step does nothing. The install keeps other browsers in the Playwright cache; set `PLAYWRIGHT_SKIP_BROWSER_GC=0` to let it remove them. On a machine that already has the browser, or has no network, set `E2E_SKIP_BROWSER_INSTALL=1` to skip it, and install it yourself from the build output:

```bash
pwsh bin/Debug/net10.0/playwright.ps1 (or `net11.0`) install chromium
```

Or, with the `e2e` tool (see [Subscriptions](#subscriptions)), `e2e install [chromium|firefox|webkit ...] [--with-deps]`. It downloads the browsers for the Playwright version `E2E` runs, installs Chromium when none is named, and `--with-deps` adds the system libraries on Linux. An unknown option or browser exits 2.

## A test

```csharp
using E2E;
using E2E.NUnit;
using NUnit.Framework;

public sealed class BillingTests : E2ETest
{
    protected override IAgentModel? CreateModel() =>
        new OpenAiCompatibleModel(new OpenAiCompatibleModelOptions { Model = "gpt-4.1-mini" });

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

`E2ETest` starts a `WebEngine` session for each `[Test]`. Override `CreateEngine` with a `DocumentEngine` when the test should not open a browser, or with a `WebEngine` whose `Connect` attaches to a remote Chromium over CDP (see [Attach to a running Chromium](#attach-to-a-running-chromium)), or whose `Browser` leases hosted browsers (see [Hosted browsers](#hosted-browsers)). An `act` that a later `assert`, `waitFor`, or locator `Expect` verifies is recorded. The next run replays those actions with no model calls until the screen no longer matches. See [Self-healing tests](#self-healing-tests). In `read-write` mode, when the test ends, verified acts are written and unverified acts that recorded or replayed are evicted, whether it passed, failed, or was skipped. A model outage leaves existing entries in place, unless a failure on the app implicated them too, and an `E2ETest` run whose cancellation token was cancelled writes and evicts nothing. A `Standalone` attempt that is disposed without completion still writes and evicts, even when its token was cancelled. `read-only` and `cache.strict` never write or evict. `[Retry]` runs the later attempts live, and they still record. Tests that never call the agent need no model. A judgment (`AssertAsync`, `WaitForAsync`, `ExtractAsync`) reads the text snapshot of the screen. Pass `Vision = VisionMode.On` to show it a masked screenshot too, or `VisionMode.Only` for the screenshot alone, when the answer is in pixels. After a test fills a `Secret`, no pixels reach a model. Screenshots kept as artifacts stay on and mask secure fields only.

### Attach to a running Chromium

Use `Connect` when another process or service already owns the browser. For a browser-level WebSocket URL, pass the complete endpoint, including any path or signed query. For example, the [Cloudbrowser connection guide](https://cloudbrowser.tv/docs/connections) shows how to issue a browser-scoped CDP link. Keep an authenticated URL in a secret environment variable.

```csharp
var endpoint = Environment.GetEnvironmentVariable("BROWSER_CDP_URL")
    ?? throw new InvalidOperationException("Set BROWSER_CDP_URL to the browser's CDP endpoint.");

await using var engine = new WebEngine(new WebEngineOptions
{
    Connect = new WebConnectOptions
    {
        CdpEndpoint = _ => Task.FromResult<CdpTarget>(endpoint),
    },
});
```

If the endpoint requires headers, return a `CdpTarget` with its `Endpoint` and `Headers`. These headers authenticate the CDP connection. `WebEngineOptions.Headers` configures page requests.

Without a reconnect resolver, each attempt creates an isolated context inside the attached Chromium. Disposing the session closes that context. The browser owner still handles browser shutdown and any connection-link revocation. For an attempt that must keep its tab across a transport dropout, use [CDP recovery](#recovering-a-cdp-transport).

### Recovering a CDP transport

`WebConnectOptions.ReconnectEndpoint` opts into recovery of the same remote browser after its CDP transport disconnects. This mode uses the browser's persistent default context, because Chrome deletes ordinary Playwright contexts when their transport detaches.

```csharp
new WebEngine(new WebEngineOptions
{
    Connect = new WebConnectOptions
    {
        CdpEndpoint = ct => hosted.ProvisionAsync(ct),
        ReconnectEndpoint = ct => hosted.EndpointAsync(ct),
    },
});
```

In this mode, `CdpEndpoint` provisions a fresh, dedicated browser at every attempt start, including retries. The engine rejects a browser reused by a previous attempt of the same `WebEngine`. The remote must have only its default context, and the host owns the browser: disposing the session closes the connection, not the browser. The attempt's first page is the browser's own first tab, navigated to `about:blank`.

After a disconnect, the next operation calls `ReconnectEndpoint` once, bounded by the action timeout and its cancellation token. This resolver must return the existing browser's endpoint. The engine verifies the default context id and the original page's target id; a URL match is not enough to pick a replacement tab. Recovery also requires the page's frames to keep the closed shadow root hook, which a document that navigated while disconnected lost. A different browser, a missing page, or a resolver that runs out of time fails the attempt, and every later operation fails the same way. Recovery never repeats an operation that was already dispatched. Route handlers and init scripts, configured and added, are reattached, and each document still runs every init script once. After a reconnect, `PerformAsync`, the agent's key press, and the viewport swipe fail with `NODE_STALE` until the screen is observed again; the `WebContext` keyboard and mouse keep working. An observed node's element handle is made from the observation's in-page array the first time an action reaches for it, and a ref still names the element the walk read, not whatever sits at that position later; an element that is gone, a document replaced since the walk, a newer observation, an app restart, or a state reset makes the ref a retryable `NODE_STALE`.

Persistent recovery does not support `Headers`, `BasicAuth`, `UserAgent`, `Locale`, or `TimezoneId` (`INVALID_CONFIG`), or `Context.Storage.ClearAsync` (`UNSUPPORTED_CAPABILITY`). `App.RestartAsync` remains available. `ColorScheme` and `ReducedMotion` work in this mode: the engine sets them on each page it opens. Omit `ReconnectEndpoint` to keep a new, isolated context per attempt.

### Hosted browsers

`WebEngineOptions.Browser` takes an `IBrowserProvider`: an object that leases a browser from a service and hands back the endpoint to attach to. The engine attaches over CDP the way `Connect` does, or with Playwright's own protocol when the lease's `Protocol` is `BrowserProtocol.Playwright` (.NET-only; the TestMu grid needs it), opening its own browser context then, and adds the lifecycle `Connect` lacks: it asks for a browser when one is needed and gives it back when its scope ends, on every exit path, so a session billed by the minute stops when the run no longer uses it. The engine knows no vendor; for any service a provider is a few dozen lines in your project. A provider implies Chromium and cannot be combined with `Connect`. Add `Viewport = null` when the service shows the window in a live view, so the page fills the window.

```csharp
public interface IBrowserProvider
{
    string Name { get; }                                       // label in progress lines and error messages
    BrowserProviderScope Scope => BrowserProviderScope.Worker; // Worker: a browser per worker slot. Attempt: a fresh browser per attempt.
    Task<BrowserLease> AcquireAsync(BrowserRequest request, CancellationToken cancellationToken);
    Task ReleaseAsync(BrowserLease lease, BrowserReleaseContext context, CancellationToken cancellationToken);
    Task<IReadOnlyList<string>> SweepAsync(BrowserReleaseContext context, CancellationToken cancellationToken); // optional
    BrowserProviderDownloads? Downloads => null;               // optional: serves downloads of a browser on another machine
    Task<ProviderRecording?> RecordAsync(BrowserLease lease, ProviderRecordContext context, CancellationToken cancellationToken); // optional
}

public class BrowserLease
{
    public string Id { get; init; }                 // the provider's handle (a session id), handed back to ReleaseAsync
    public string CdpEndpoint { get; init; }        // ws://, wss://, or http:// DevTools endpoint to attach to
    public string? ReconnectEndpoint { get; init; } // to reattach to the same browser after a transport drop; per-attempt leases only
}
```

`AcquireAsync` receives the run id, target, worker slot and slot count, the attempt id for a per-attempt lease, the run's environment, and a `Log` that reaches the reporter (an engine started without a runner has no reporter and drops those lines). Read tokens from `request.Env`, not from the process environment. A lease is data: only `Id`, `CdpEndpoint`, `ReconnectEndpoint`, and `Protocol` travel to a worker, and `ReleaseAsync` gets back the object `AcquireAsync` returned, so a provider can derive from `BrowserLease` and keep its own fields on it. Every lease is released exactly once, by the side that acquired it.

`BrowserProviderScope.Worker`, the default, leases one browser per worker slot when the run starts, all slots at once, and each worker attaches to its own for every attempt it runs. A runner calls `WebEngine.PrepareAsync` once per target before any worker starts, `Init` in each worker, and `FinishAsync` after the last worker ended. Every lease granted is held, so a slot that fails to lease ends the run before any test and the leases that succeeded are still released. When a worker's browser drops, the worker leases a replacement itself at its next attempt and releases it when the worker is disposed (`DisposeAsync`); the dead lease stays with the runner, which releases it in `FinishAsync`. A worker that dies cannot release what it acquired. Implement `SweepAsync` to have `FinishAsync` release those too: it runs once per target after the leases the runner holds were released, finds every lease tagged with the run id and the target at the service, releases it, and returns the ids, which are logged. A sweep that fails is logged and fails nothing.

`BrowserProviderScope.Attempt` leases a fresh browser at every attempt start, retries included, and releases it when the session is disposed, also after a start that failed. A lease that arrives once the attempt was cancelled or ended is given straight back. A `Playwright` lease is refused in this scope, because its connection cannot be reattached. The attempt rides the browser's persistent default context, so the remote must contain only that context, and the limits of [`Connect.ReconnectEndpoint`](#recovering-a-cdp-transport) apply: no `Headers`, `BasicAuth`, `UserAgent`, `Locale`, or `TimezoneId` (`INVALID_CONFIG`), and no `Context.Storage.ClearAsync` (`UNSUPPORTED_CAPABILITY`). After a transport drop the next operation reattaches through the lease's `ReconnectEndpoint`, or `CdpEndpoint` when it has none, and the engine checks that it is the same browser.

`Downloads` and `RecordAsync` are the two hooks for a service that holds the browser's files and screen. `Downloads` names a directory `Dir` on the browser's machine (an absolute POSIX or Windows path) and a `ReadAsync(lease, file, context, ct)` that returns the bytes of a finished file under it, so a download on a browser the runner cannot reach can be read back. `RecordAsync` starts the service's own recording of the leased browser and returns a `ProviderRecording`: its `StartedAt`, and `StopAsync`, which either writes a file into the directory it is given and returns `new ProviderRecordingResult { File = "replay.mp4" }`, or returns `{ Url, MediaType }` for a recording the service keeps. `ProviderRecordings.StopProviderRecordingAsync` ends a recording and checks it into a `VideoFile` (`video/<file>`) or a `VideoLink`, refusing a file that was not written, a non-`http(s)` URL, and a link without a media type. A provider that cannot record a browser returns null, and the engine records the screencast of the page instead. An attempt that records video calls `RecordAsync` once its page is open and stops the recording when the attempt ends. `WebContext.WaitForDownloadAsync` calls `Downloads`: the browser saves each download under `Dir`, and the engine reads the finished file back through `ReadAsync` into the attempt's `downloads` folder. Without `Downloads`, a download on a browser on another machine fails with `ENGINE_FAILURE`, naming the provider.

The test base classes need no runner. A `WebEngine` whose `Init` never ran leases for the one attempt it starts, reading the process environment, and gives the lease back when the session ends:

```csharp
protected override IEngine CreateEngine() => new WebEngine(new WebEngineOptions
{
    Browser = new HostedBrowsers("https://browsers.example.com"),
    Viewport = null,
});
```

A provider against a typical session API has three requests: create a session, poll it until it exposes a DevTools endpoint, stop it.

```csharp
public sealed class HostedBrowsers(string serviceUrl) : IBrowserProvider
{
    private static readonly HttpClient Http = new();

    public string Name => "hosted-browsers";

    public async Task<BrowserLease> AcquireAsync(BrowserRequest request, CancellationToken cancellationToken)
    {
        var token = request.Env.GetValueOrDefault("BROWSER_SERVICE_TOKEN");
        if (string.IsNullOrEmpty(token))
        {
            throw new InvalidOperationException("BROWSER_SERVICE_TOKEN is not set");
        }

        // 1. Ask for a browser; name the session after the run so it can be found later.
        var name = $"e2e {request.RunId} {request.TargetName} {request.AttemptId ?? $"slot {request.Slot + 1} of {request.Slots}"}";
        using var created = await Http.SendAsync(Authorized(HttpMethod.Post, $"{serviceUrl}/sessions", token, JsonContent.Create(new { name })), cancellationToken);
        created.EnsureSuccessStatusCode();
        var id = (await created.Content.ReadFromJsonAsync<Session>(cancellationToken))!.Id;

        // 2. Wait until the session exposes its DevTools endpoint. A lease the engine never receives is never released, so stop the session on any failure.
        try
        {
            while (true)
            {
                using var response = await Http.SendAsync(Authorized(HttpMethod.Get, $"{serviceUrl}/sessions/{id}", token), cancellationToken);
                response.EnsureSuccessStatusCode();
                var session = (await response.Content.ReadFromJsonAsync<Session>(cancellationToken))!;
                if (session.Status == "ready" && session.CdpUrl is not null)
                {
                    return new BrowserLease { Id = id, CdpEndpoint = session.CdpUrl };
                }

                if (session.Status != "starting")
                {
                    throw new InvalidOperationException($"browser service: session {id} is {session.Status}");
                }

                await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);
            }
        }
        catch
        {
            await StopAsync(id, token);
            throw;
        }
    }

    public async Task ReleaseAsync(BrowserLease lease, BrowserReleaseContext context, CancellationToken cancellationToken)
    {
        // 3. Stop the session; the run waits for this within the cleanup timeout.
        await StopAsync(lease.Id, context.Env.GetValueOrDefault("BROWSER_SERVICE_TOKEN") ?? "", cancellationToken);
    }

    private async Task StopAsync(string id, string token, CancellationToken cancellationToken = default)
    {
        using var response = await Http.SendAsync(Authorized(HttpMethod.Post, $"{serviceUrl}/sessions/{id}/stop", token), cancellationToken);
    }

    private static HttpRequestMessage Authorized(HttpMethod method, string url, string token, HttpContent? content = null) =>
        new(method, url) { Content = content, Headers = { Authorization = new("Bearer", token) } };

    private sealed record Session(string Id, string Status, string? CdpUrl);
}
```

### xUnit v3

`E2E.XUnit.V3.E2ETest` has the same members and reads the same config. Write `[Fact]` or `[Theory]` tests. It differs from the NUnit fixture in a few ways:

- `Expect.Soft` failures fail the test when it is disposed, in one `ASSERTION_FAILED`.
- xUnit has no retry, so every test is a first attempt and can replay.
- The session already stops on `Xunit.TestContext.Current.CancellationToken`, so a call does not need it. You can turn off the analyzer rule `xUnit1051` for E2E calls.
- `Expect.Poll` takes a predicate through `ToSatisfyAsync`. There is no `ToMatchAsync`.
- `E2E` and `Xunit` both have a `TestContext`. With both `using` lines, write `Xunit.TestContext.Current` for the xUnit one.

xUnit v2 is not supported. It cannot read a test's result during cleanup, and the replay cache needs that result.

### TUnit

`E2E.TUnit.E2ETest` has the same members and reads the same config. Write `[Test]` methods, with `[Arguments]` for data rows. TUnit builds a new instance of the class for each test. It differs from the NUnit fixture in a few ways:

- A before-test hook starts the session, and an after-test hook commits the replay cache. Your own `[After(Test)]` hook runs before the commit.
- `Expect.Soft` failures fail the test when its after-test hook runs, in one `ASSERTION_FAILED`. A soft failure before `Skip.Test(...)` fails the test.
- The first attempt can replay. `[Retry]` attempts run live and still record.
- The session stops on the test's cancellation token, so a call does not need it.
- `Expect.Poll` takes a predicate through `ToSatisfyAsync`. There is no `ToMatchAsync`.
- `E2ERunFixture` works as in the other adapters (reporters, app-command shutdown, `--changed-since`, `--last-failed`), but TUnit has no assembly fixture to register: derive a public class with a public parameterless constructor in the test project (`public sealed class AppCommands : E2ERunFixture;`) and a test-session hook finds it by reflection. A project with no such class runs none of it.
- Saved sessions: write `[Test]` and `[E2ESetup("title", Saves = ["admin"])]` on the sign-in test (TUnit does not let a library define a test attribute, so `[E2ESetup]` goes beside `[Test]`), and `[E2ESession("admin")]` on the tests that restore it. The setup test gets the highest execution priority. TUnit runs tests in parallel, so a setup test and the test that restores its session can start together: put `[NotInParallel]` on the class if the setup must not run twice.
- Mobile and Windows tests: `E2E.Mobile.TUnit` (`MobileAppTest`) and `E2E.WinApp.TUnit` (`WinAppTest`).
- On .NET SDK 10 and later, `dotnet test` needs `{ "test": { "runner": "Microsoft.Testing.Platform" } }` in a `global.json`, because TUnit runs on Microsoft.Testing.Platform. Filter with `dotnet test --treenode-filter "/*/*/*/*[Category=RealModel]"`, or run the project with `dotnet run`.

## Config

`E2ETest` reads the nearest `e2e.config.json` above the test assembly directory, then above the working directory. The shape follows upstream `e2e.config.ts`. Every key is optional, and an unknown key fails with `INVALID_CONFIG`.

```json
{
  "targets": [{ "platform": "web", "app": { "url": "http://127.0.0.1:4173" } }],
  "timeout": 120000,
  "launchTimeout": 60000,
  "actionTimeout": 30000,
  "assertionTimeout": 5000,
  "cleanupTimeout": 30000,
  "agents": {
    "default": {
      "model": "gpt-4.1-mini",
      "baseUrl": "https://api.openai.com/v1",
      "apiKeyEnv": "OPENAI_API_KEY"
    }
  },
  "cache": { "mode": "read-write", "dir": ".e2e/cache", "strict": false },
  "secrets": { "stripe-key": null }
}
```

There is no default model and no shared API key. `baseUrl` can point at any OpenAI-compatible server, including a local one. Tests without agent steps ignore it.

A device test declares its app on the target, `"targets": [{ "platform": "ios", "app": { "bundleId": "com.example.app", "appPath": "build/App.app" } }]`, and derives from `MobileAppTest` of `E2E.Mobile.NUnit`, `E2E.Mobile.XUnit.V3`, or `E2E.Mobile.TUnit`.

`trace` and `video` choose which attempts record: `off`, `on`, `retain-on-failure`, `on-first-retry`, or `on-all-retries`. They go at the config root or on the target, and `E2E_TRACE` and `E2E_VIDEO` replace them for one run. The defaults are `retain-on-failure` and `off`. The port records `video` on the web engine and writes a trace page, `trace.md`, for each attempt that keeps one (see Trace page below).

### Trace page

With `trace` on for an attempt, the session writes `.e2e/results/<result>/trace.md` when it is released. The default, `retain-on-failure`, keeps the page of every attempt that did not pass. The page is markdown, for you or a coding agent to open. It names the error and the line to look at, then lists every step with its duration, model calls, the hook it ran in, the cache's decision for an agent step, and how the screen changed since the step before. Under a step it tells the node an action landed on, what an assertion read while it waited, where the page went on its own, and what the app logged meanwhile (console output, uncaught errors, failed requests); the web engine collects the app log. It ends with the screen at failure (the location, a screenshot, the screen as the agent reads it, and for a locator that matched nothing, the nodes closest to what it asked for), the video, and what the attempt ran on. Each retry is a separate attempt and overwrites the page of the one before it. Text from the app is escaped, and secrets are redacted. The agent's turns are not recorded yet. A failed locator or matcher also carries its facts on the exception, `E2EException.Details`: the locator, what it expected and observed, how many nodes matched, what it asked for, and how long it waited. See [COMPATIBILITY.md](COMPATIBILITY.md#trace-page).

### Video

With `video` on, an attempt on the web engine writes `video/video.webm` under `.e2e/results/<result>/attempt-<n>/`. A screencast belongs to one page, so each later page the attempt opens (after `App.RestartAsync`, `Context.Storage.ClearAsync`, or a reconnect) adds a segment, `video/video-part<n>.webm`, and each segment has the instant it began, `StartedAt`. `retain-on-failure` records every attempt and deletes the video of one that passed. A browser provider that records (Kernel's `replay.mp4`, Revyl's `recording.mp4`) records in place of the screencast, and writes its own file, or gives a link and no local file. The `video.webm` files are the screencast's. `MobileEngine` on a local simulator or emulator records the whole device screen to `video/video.mp4` with agent-device, with the taps shown when `MobileOptions.VideoTouches` is `true` (off by default, so the recording is the plain screen); a hosted device provider's own recording is not used yet. `new WebEngineOptions { Screencast = new WebScreencastOptions { Size = new WebViewport(960, 540), Quality = 70 } }` sets the frame size and the JPEG quality of the screencast; the size defaults to the page's viewport. A mode set on the target or on a test is required: an engine that cannot record it (`DocumentEngine`, the MAUI DevFlow engine) fails the attempt with `UNSUPPORTED_CAPABILITY` as its session opens. A mode from the config root or `E2E_VIDEO` skips such an engine. The retry modes (`on-first-retry`, `on-all-retries`) need NUnit `[Retry]`; xUnit v3 has no retry, so they record nothing there. A video masks nothing and keeps what the screen showed, secrets included.

`E2E_DEBUG=1` (or `true`) is the port's `--debug`. Each test then writes a table of its phase timings (`session.launch`, `test.body`, `session.close`, `agent.observe`, `agent.model`, `agent.action`) to stderr when it ends, then a table with one row per agent step (time, model calls, tokens in and out, cache share, cost), and keeps the transcript of each agent step. See [COMPATIBILITY.md](COMPATIBILITY.md#debug).

`E2E_AGENT=<name>` is the port's `--agent`: the agent that calls use when neither the call nor the test (`[Agent("name")]` on a class or method) names one. See [COMPATIBILITY.md](COMPATIBILITY.md#agents).

`E2E_AI_TRACE=1` (or `true`) is the port's `--ai-trace`. Each test then records every model call, and the test process writes them to `.e2e/ai-trace-<process id>.json` in the shape `npx unbox-ai` reads. See [COMPATIBILITY.md](COMPATIBILITY.md#ai-trace).

`provider` picks who serves `model` and `judge`. Unset, it is `openai` (chat completions). `baseUrl` and `apiKeyEnv` default to the provider's own:

| `provider` | Key | Notes |
| --- | --- | --- |
| `openai` | `OPENAI_API_KEY` | Chat completions |
| `openai-responses` | `OPENAI_API_KEY` | The Responses API, as the AI SDK's `openai(id)` |
| `azure` | `AZURE_API_KEY` | Responses API at `https://$AZURE_RESOURCE_NAME.openai.azure.com/openai/v1`, or `baseUrl`. `model` is the deployment |
| `anthropic` | `ANTHROPIC_API_KEY` | Messages API, with prompt-cache breakpoints |
| `google` | `GOOGLE_GENERATIVE_AI_API_KEY` | Gemini API |
| `bedrock` | `AWS_BEARER_TOKEN_BEDROCK`, or AWS credentials: `AWS_ACCESS_KEY_ID` and `AWS_SECRET_ACCESS_KEY`, else the AWS credential chain (`AWS_PROFILE` or the default profile, SSO, container and instance roles) | Converse API in `AWS_REGION` |
| `xai` | `XAI_API_KEY` | SpaceXAI API |
| `openrouter` | `OPENROUTER_API_KEY` | Model ids such as `openai/gpt-6-luna-fast` |
| `gateway` | `AI_GATEWAY_API_KEY`, else `VERCEL_OIDC_TOKEN` | Vercel AI Gateway |
| `openai-compatible` | `LLM_API_KEY`, optional | Any `/v1/chat/completions` server; `baseUrl` is required |
| `chatgpt`, `copilot`, `grok`, `opencode-console` | The stored login | Subscriptions, below |

An `apiKeyEnv` you set wins over the provider's default, so remove it when you switch providers. Otherwise the client reads the old variable, sends no key, and the provider answers 401.

`anthropic` needs a key scoped to a workspace (`sk-ant-api03-...`). A user key (`sk-ant-usr-...`) fails with a 400 that asks for an `anthropic-workspace-id` header, and the config cannot send one.

Claude Opus 5.5, Sonnet 5.5, and Fable 5.1 bind each thinking block to the system prompt, the tool list, and the messages before it, and can reject a request that replays the block after one changed. An agent step keeps its prompt fixed, and once it rewrites an earlier message (an executor's `PrepareMessages` changed it, or the history was shrunk after a context overflow) it stops sending the thinking from that message on. Its forced conclusion turn offers only `complete_step`, so it stops sending the earlier thinking then too. The step's turns note it.

In code, `ModelProviders` builds the same clients (`ModelProviders.Anthropic("claude-sonnet-5")`), and `AnthropicModel`, `GoogleModel`, `BedrockModel`, `OpenAiResponsesModel`, and `OpenAiCompatibleModel` take full options.

### Subscriptions

A ChatGPT Plus/Pro, GitHub Copilot, OpenCode Console (Zen and Go), or SuperGrok/X Premium+ plan can serve the agent instead of an API key. Sign in once with the `e2e` tool:

```bash
dotnet tool install --global E2E.Cli
e2e login openai            # or github-copilot, opencode-console, spacexsi
e2e models openai           # the model ids the plan serves
```

Then set `"provider": "chatgpt"` (or `copilot`, `opencode-console`, `grok`) with one of those ids, or use `Subscriptions.ChatGpt("gpt-6-luna")` in code. `e2e login openai --device` works without a browser, and `e2e login github-copilot` reuses `gh auth token` (or takes `--client-id` of your own OAuth App, and `--enterprise-url` for GitHub Enterprise). The login is stored in `~/.config/e2e/oauth.json`, the file upstream's `npx e2e login` writes, so a login made with either tool serves both. `E2E_OAUTH_CREDENTIALS` holding that JSON stands in for the file, and `OPENCODE_API_KEY` (a Console service account API key or an OpenCode Go subscription API key) replaces an OpenCode Console login, for the model and for `e2e models opencode-console`. Use API keys in CI.

A Claude Pro or Max plan cannot serve the agent. Anthropic allows that login only in its own apps. To run Claude on a subscription, use GitHub Copilot. Copilot writes model ids with a dot (`claude-sonnet-5.5`), where the Anthropic API uses a dash (`claude-sonnet-5-5`), so take the id from `e2e models github-copilot`:

```json
"agents": { "default": { "provider": "copilot", "model": "claude-sonnet-5.5" } }
```

From a clone of this repo, run the tool with `dotnet run --project src/E2E.Cli -- login github-copilot`.

An agent entry also takes `judge` (the model id for `assert`, `waitFor`, and `extract`), `system`, `context`, `maxSteps`, `maxModelCalls`, `judgmentTimeout`, `maxObservationBytes` (the most bytes of the screen one model request carries, 1024 through 16777216, 262144 by default), `maxInputTokens` (the input one model request may carry, 1 through 1000000, 64000 by default; a dense screen is cut to fit under it), `maxContextBytes` (the bytes `context` may take, 1024 through 65536, 16384 by default; a context that leaves the screen no room under `maxInputTokens` fails the config load), and `providerOptions`. `agents` can name more agents than `default`; a call picks one with its `Agent` option, such as `new ActOptions { Agent = "careful" }`. Project tools written as code (`AgentTools` on the fixture) are not config keys; see topic `agent`. A config can declare a project tool as a command, with `tools` in the agents entry. A command tool is an entry of `tools` in the agents entry: `{ "description": ..., "mutates": false, "command": ["program", "arg"], "inputSchema": {...}, "platforms": ["web"] }`. The tool runs the command in the project root with the model's input as JSON on stdin, answers what the command wrote on stdout, and fails the call when it exits with a code other than 0 or runs past two minutes. What it writes on stderr is printed on the server's stderr, with the config's secrets redacted. `e2e mcp` serves it beside the session's own tools. So is a custom executor (`AgentExecutor` on the fixture, `AgentOptions.Executor`), which replaces the built-in agent for `act` and `assert` with a `ToolLoop` of your own tools or your own `IStepExecutor`; see topic `agent`. So is the artifact store (`ArtifactStore` on the fixture, `E2ESessionOptions.ArtifactStore`): an `IArtifactStore` receives every artifact an attempt registers, a download or a video, as it is produced, with its bytes, digest, redaction label, and the run, test, attempt, and step it belongs to, and the reference it returns is recorded as the artifact's `ref`. A store that throws leaves the record with its local path and no `ref`; the run does not fail. See topic `setup`.

`cache.mode` is `off`, `read-only`, or `read-write`. Unset, it is `read-write` locally and `read-only` when `CI` is set. With `cache.strict`, `ActAsync` never calls a model: it replays its recording or fails. A recording that no longer matches fails with `REPLAY_STALE`, and a step with no recording that replays whole fails with `REPLAY_MISSING`. Under `cache.strict`, retries replay too, and the run never writes the cache. `cache.strict` with `cache.mode` `off` is `INVALID_CONFIG`; `E2E_NO_CACHE=1` still overrides a config that sets it. `cache.dir` resolves against the config file's directory. `E2E_CACHE_DIR` replaces it, so checkouts and worktrees of one project can share a replay cache without editing the config; the mode stays as configured. Parallel runs can share the directory: each write replaces its entry file atomically, and two writers on one key leave the last write. On Windows, a write the file system refuses while another write replaces the same entry, or while a reader holds it open, is retried for a moment before the step reports it as not written.

A cache entry belongs to one test, instruction, set of params, and agent. Each of these changes causes a miss: renaming the test or its class, changing the instruction or an ordinary param, running with another configured agent, changing the agent's `context` or a test's `[AgentContext]` (a secret in it enters the key as its name only), or switching to another engine. Changing the model doesn't cause a miss.

A recording follows the app to another port or host that shares its `app.identity`. An agent `navigate` to a full URL on the app is recorded without the origin, as its path, query, and fragment, so the step replays on the origin the app runs on then. Re-record older entries to pick this up.

### Self-healing tests

A self-healing test keeps passing when the UI changes under a recorded `Agent.ActAsync` step. The replay runs the recording until it no longer matches the screen. Then it hands the rest of the step to the agent, which finishes the goal from the current screen. In `read-write` mode, the same run can save the new flow once a later check passes. Such a step reports `ActResult.Cache.Mode` `agent-concluded`.

Take a step recorded with two actions, and a button that was renamed since:

```csharp
[Test]
public async Task Applies_a_discount_code()
{
    await Screen.NavigateAsync("/checkout");
    await Agent.ActAsync("apply the discount code SUMMER");
    await Expect.That(Screen.GetByRole("status")).ToHaveTextAsync("10% off");
}
```

1. The replay types `SUMMER` into the `Discount code` field without a model call.
2. The replay looks for the recorded button `Apply`. The button is now `Redeem`, so no control matches within 15 seconds (`ReplayTimeout`). The replay stops with `target-not-found`.
3. The agent gets the step with a record of what the replay did. It reads the screen, sees `Redeem`, and taps it.
4. The `Expect` passes. At the end of the attempt, the session saves the new recording, with `Redeem` in place of `Apply`.
5. The next run replays the whole step without a model call.

The replay never guesses. Once the replay has performed an action, a recorded control that no longer matches is a hand-off, never a tap on the closest control.

The agent's first prompt lists the actions the replay already performed, says why it stopped (`Replay stopped (target-not-found) after 1 of 2 recorded actions.`), and tells it to continue from the current screen without redoing them. When every recorded action ran but the screen does not show the recorded end state (`end-mismatch`), the prompt adds a warning to check whether the step took effect. When an action failed and may have reached the app (`action-uncertain`), the prompt adds a warning to verify the current state before doing anything like it again. The replayed actions count toward the step's action budget and deadline. When the replay stops before it performs any action, whatever the reason (the target is not found or is ambiguous, the recording has a gap, the entry is invalid, the recording started on another screen (`wrong-context`), or the first action failed (`action-failed`) or may have reached the app (`action-uncertain`)), the step is a miss, not a hand-off: outside `cache.strict`, the agent runs it from the beginning with no notice, and under `cache.strict` the step fails with `REPLAY_STALE` (except for `gap`). A custom executor gets the hand-off in `StepExecutorContext.ReplayedPrefix` and must continue from the current screen too.

A healed step records again like a new step: in `read-write` mode, and only when a check after it passes, such as a locator assertion or `Agent.AssertAsync`. Then the recording is saved with the new controls and end state, unless the store rejected the write (`not-written`). Otherwise the old entry goes away:

- The step failed. The next run doesn't replay a flow that broke.
- No check passed after the step.
- The step changed nothing the replay could check, so there is no new flow to save.
- The agent had to act to fix an `end-mismatch`. The next verified run records a clean flow, not the failed flow plus the fix.

When no model answered or the run was cancelled, the entry stays as it is. The trace page's `cache:` line says what happened, and `ActResult.Cache` carries the same record (`ReplayedActions`, `TotalActions`, `Reason`, `Detail`).

The agent heals toward the goal in the instruction, not toward the recorded clicks. If the discount button moved, the agent finds it. If discounts stop working, the step or the check after it fails. A goal can still pass in a way you didn't intend, for example with a different discount, so follow each `ActAsync` with a deterministic check of the result, such as the `ToHaveTextAsync("10% off")` above. That check runs on every run, replayed or healed.

With `CI` set and `cache.mode` unset, the cache is `read-only`, so a healed step isn't saved. It hands off again on every CI run and pays for model calls each time. Record it again in a local `read-write` run, then commit `.e2e/cache/`. To fail instead of heal, run CI with `cache.strict`. A step whose recording no longer replays fails with `REPLAY_STALE` and makes no model call.

### Rerun a test while you fix it

While you fix a failing test, run only that test (`dotnet test --filter "FullyQualifiedName~<Class>.<Method>"`; use `=` with the full name when another test name contains it) and keep the cache `read-write`, the local default, and outside `cache.strict`, which never writes. With `CI` set, an unset mode is `read-only`. A failed run keeps the recordings a check confirmed before the failure, and the next run replays those goals without model calls, as long as each replay still matches the screen. For a MAUI app you drive through DevFlow, the mobile reference has the loop (topic `mobile`, section "A MAUI app with DevFlow"): `dotnet watch` applies your edit to the running app, and you run the one test again.

1. Set `actionTimeout` to `5000` while you iterate, so a wrong locator fails after 5 s instead of 30 s.
2. Don't rename the test or its class, or reword a goal that passes. Each causes a miss: a rename for every goal in the test, a reworded goal for itself.
3. Take NUnit `[Retry]` off the test (xUnit v3 has none). Only the first attempt replays outside `cache.strict`, so a retry runs every goal live.
4. When the test passes, run it one time with `"cache": { "mode": "off" }`. Every goal runs live, which shows the agent still reaches it without a recording.

Each secret reads `E2E_SECRET_<NAME>` first, then the config value. `null` means the variable is required. A test gets one with `Secrets.Get("stripe-key")`. Secret values passed to an act never enter cache entries: a name or test id that shows one is stored as `<secret:name>`.

A fixture overrides any value with the matching property, such as `BaseUrl`, `CacheMode`, or `ActionTimeout`, or replaces the whole config by overriding `Config`.

### Evidence screenshots

`Screen.ScreenshotAsync(label)` saves a redacted screenshot under the attempt's `screenshots/` directory and returns the absolute path of the file it wrote (`<number>-<label>.png`; `new AppScreenshotOptions { FullPage = true }` captures the whole page on the web and Electron engines, and `Clip = new ScreenshotClip(x, y, width, height)` one rectangle of the viewport, or of the page with `FullPage`); the report records the path relative to the artifact root. It masks secure fields only, after a `Secret` fill too, so a secret the app shows anywhere else is in the image. The screenshots a model sees (`Vision = On`, `Only`, the agent's own looks, `e2e mcp`, and `e2e explore` findings) work the same way: a generic secret filled into a plain input, or a value the app shows outside a secure field, reaches your model provider, so use test credentials. It fails with `UNSUPPORTED_CAPABILITY` on an engine that keeps no screenshot artifact, on `FullPage` with an engine that cannot capture the whole page, and on a `Clip` of the viewport with an engine that reports no viewport. The web, mobile, and Windows engines keep screenshot artifacts. A secret spelled into the label is redacted before it names the file.

## Visual comparison

`ToHaveScreenshotAsync` compares what the app shows against a PNG stored next to the test file; on a screen it also takes `FullPage` and `Clip` (a `ScreenScreenshotOptions`). It works on the web engine only; `DocumentEngine` fails with `UNSUPPORTED_CAPABILITY`.

```csharp
await Expect.That(Screen).ToHaveScreenshotAsync("checkout.png");
await Expect.That(Screen.GetByRole("button", "Pay")).ToHaveScreenshotAsync("pay-button.png");
await Expect.That(Screen).ToHaveScreenshotAsync("feed.png", new ScreenshotOptions
{
    Mask = [Screen.GetByTestId("timestamp")],
    MaxDiffPixels = 50,
});
```

`Expect.That(Screen)` compares the whole viewport. `Expect.That(locator)` compares the box of its one match, scrolled into view first. Without a name the screenshot is named after the test, `my-test-title-1`.

- **Stored at** `<test file>-snapshots/<name>-<target>-<os>.png`, for example `CheckoutTests.cs-snapshots/checkout-web-linux.png`. The test file is the file the call is written in. The OS is `darwin`, `linux`, or `win32`. Commit the files. To keep them somewhere else, or to share one file between operating systems, set [`snapshotPathTemplate`](docs-site/src/content/docs/reference/config.mdx) in `e2e.config.json`, for example `"__screenshots__/{testFilePath}/{arg}-{target}{ext}"`. A workflow that uploads the screenshots from the project then uploads that folder.
- **Missing.** The first run writes the screenshot and fails. Look at it, commit it, and run again. In CI (`CI` set) nothing is written into the project: the screenshot is attached under `.e2e/results/` at `snapshots/<path in the project>`, so it can be downloaded and committed.
- **Ignore.** `"ignoreSnapshots": true` in `e2e.config.json`, or `E2E_IGNORE_SNAPSHOTS=1 dotnet test` for one run, passes every `ToHaveScreenshotAsync` without comparing and writes nothing, for a machine with no stored screenshots of its own. A fixture can override `IgnoreSnapshots`.
- **Update.** `E2E_UPDATE_SNAPSHOTS=1 dotnet test` writes each missing or different screenshot and passes. A fixture can also override `UpdateSnapshots`. Screenshots are per OS, so write CI's from a CI job.
- **Different.** The matcher captures again until one matches or the assertion timeout passes, then fails with the number of differing pixels and three images under `.e2e/results/<result>/attempt-<n>/screenshots/`: `-diff`, `-actual`, and `-expected`.
- **Options.** `Threshold` (0 to 1, default 0.2), `MaxDiffPixels`, `MaxDiffPixelRatio` (the smaller wins when both are set), `Mask`, `MaskColor` (`#rrggbb`, default `#ff00ff`), and `Timeout`. `.Not` passes once the screen differs from a stored screenshot.
- **Secrets.** Secure fields are covered in every screenshot. After a test fills a `Secret`, the matcher still compares. It masks secure fields only, so a secret the app shows anywhere else is in the image.

## Exploring an app

`e2e explore` and `Explore.ExploreAsync` give the agent a goal instead of a test. It plans one step at a time, drives the app, and reports each defect it has evidence of, with a screenshot. It reads the same `e2e.config.json` and needs a target and an agent with a model.

```bash
e2e explore "Explore checkout like a first-time buyer and report anything off" --max-steps 4
```

The command prints each step and finding as it happens, then the findings with their evidence, the agent's assessment, and a summary. It exits 0 when no issue was reported, 1 when one was, 2 for a configuration error, and 3 for an engine or model provider failure. Flags: `--config`, `--target`, `--agent`, `--max-steps`, `--timeout` (milliseconds), `--headed`, `--output`, `--debug`, `--ai-trace`, `--trace [mode]`, and `--video [mode]`. A bare `--trace` or `--video` is `on`; the other modes are `off`, `retain-on-failure`, `on-first-retry`, and `on-all-retries`. An exploration is one attempt, so a retry mode keeps nothing and a notice says so. Each `E2E_USER_<NAME>_USERNAME` and `E2E_USER_<NAME>_PASSWORD` pair in the environment is an account the agent can sign in with. From code:

```csharp
var outcome = await Explore.ExploreAsync(new ExploreOptions
{
    Goal = "Explore checkout like a first-time buyer and report anything off",
    MaxSteps = 4,
});

foreach (var finding in outcome.Explore.Findings)
{
    Console.WriteLine($"{finding.Kind} {finding.Severity}: {finding.Title}");
}
```

`outcome.Status` is `Failed` when the agent reported an `issue` (a `warning` does not fail the run) and `Blocked` when it could not explore. The budgets are 1 to 100 steps and 3 minutes to 2 hours. `OnProgress` follows the run as it happens, and `Credentials` gives the accounts the agent can sign in with. The command takes `--trace`, `--video`, `--debug`, and `--ai-trace` as upstream does, and has no `--session` or `--reporter`. See [COMPATIBILITY.md](COMPATIBILITY.md#explore) and topic `explore`.

## Checking your setup

`e2e doctor` checks that `e2e explore` and `e2e mcp` can start here, without starting anything. It prints one line per check, then whether they can start:

```bash
e2e doctor
e2e doctor --json
e2e doctor --check-model
e2e doctor --target web --headed
```

| Check | Status |
| --- | --- |
| `runtime` | `pass`: the .NET version. |
| `config` | `pass` with `path` and `targets` (`name`, `platform`, `engine`), or `fail` with the `INVALID_CONFIG`, `CONFIG_NOT_FOUND`, or `UNKNOWN_TARGET` code. A failed `config` is the last check. |
| Engine checks, with `target` | What the target's engine reports, such as the web engine's `browser`: `pass` when installed, `warn` when the first run will download it, `skip` with a browser provider or `Connect`; and `init-scripts`, when `InitScripts` are set. The device engine reports agent-device's own checks (`agent-device`, `toolchain`, `ios-runner-cache`, `device` for each configured device, `target-app` for an installed `BundleId`) and `app-path` (the build `AppPath` names exists); with a device provider (Limrun, BrowserStack, TestMu, Expo) it reports only `device`, as `skip`. `engine` is `skip` when the engine has no doctor checks (the Windows, MAUI DevFlow, and document engines), and `fail` when its doctor threw, timed out, or returned a malformed check. |
| `model`, with `agent` | `model` and `judge` as `provider` and `modelId`. `pass` or `fail` for a model on an [`e2e login`](#subscriptions) (`chatgpt`, `copilot`, `grok`, `opencode-console`), from the stored login or the provider's API key variable. `unknown` for any other model, because the model reads its own credential. With `--check-model`, `pass` (`answered`) when every model answered, else `fail` with the error code, its message prefixed `model:` or `judge:` when the agent has both. `skip` when the agent has no model. |

`--config <path>` and `--target <names>` (comma-separated or repeated) are as for `e2e explore`. `--headed` checks for what a headed run needs. `--check-model` calls each agent's model, and its judge when that is a different model, once with a short prompt and the agent's provider options, with one retry and 1 minute; agents that share a model, equal provider options, and `MaxInputTokens` share the call. A reply that is not the JSON asked for, or a refusal, still counts as an answer. `--json` prints the `doctor-1` report to stdout, and only the report; its JSON Schema ships in the package as `schema/doctor-v1.schema.json`. An engine's progress lines go to stderr as `[target] line`.

It exits 0 when no check failed (`warn`, `skip`, and `unknown` never fail), 2 when a check failed, and 130 when interrupted: the check that was cut short is `fail` with `CANCELLED`, and the checks after it are left out.

An engine reports its own checks through `IDoctorEngine.DoctorAsync` (read-only and quick: it starts, installs, and leases nothing, and does not call `PrepareAsync`). `e2e doctor` gives each call 30 seconds. A throw, a timeout, a finding with an id doctor uses itself (`node`, `config`, `runtime`, `engine`, `model`) or one that is not kebab case, or a status it does not know, becomes an `engine` check with status `fail`. See [COMPATIBILITY.md](COMPATIBILITY.md#doctor).

## Hosting sessions in your own runner

`E2EHost` opens isolated per-test sessions for a runner that is not NUnit or xUnit (upstream's `openHost`). It loads the config, starts the target's app command, prepares the engine once, and opens one session at a time.

```csharp
await using var host = await E2EHost.OpenAsync(new OpenHostOptions { Cwd = projectDir });
await using var session = await host.OpenSessionAsync(new OpenSessionOptions { Name = "home screen" });
await session.Fixtures.Screen.NavigateAsync("/");
```

`OpenHostOptions.Config` takes an `E2EConfig` value instead of a file; `EngineFactory` builds the engine of a target, because a config file holds no engine. `session.CloseAsync()` returns the soft assertion, abandoned-step (`STEP_NOT_AWAITED`), and cleanup failures; `DisposeAsync` throws them as an `AggregateException`. `session.Steps()` and `OpenSessionOptions.OnStep` report the steps as `E2E.Reports` types.

## Coding agents (MCP)

`e2e init` asks which engine, model gateway (and the base URL of an `openai-compatible` one), skill locations, and MCP locations to use (each flag skips its question, and `--yes` takes the defaults without asking), lists the changes, and asks to apply them. The engine, gateway, and endpoint questions are asked only when `e2e.config.json` does not exist; the skill and MCP questions are asked only when no flag names the locations and no earlier run left any (which a rerun then refreshes). It asks before replacing a symlinked skill directory with a copy or a link (never under `--yes`, which leaves it alone), and cancelling a question or declining the plan writes nothing. Init scaffolds `e2e.config.json`, a test project (a `.csproj` named after the directory with the e2e packages at the tool's version, and an `ExampleTests.cs`; NUnit, xUnit v3 with `--framework xunit`, or TUnit with `--framework tunit`), installs the skill into `.agents/skills/e2e-dotnet` and `.claude/skills/e2e-dotnet`, registers the MCP server in `.mcp.json`, `.cursor/mcp.json`, and `.codex/config.toml`, and updates `.gitignore`. In a directory with a `.csproj` it adds only the missing package references. `--install` runs `dotnet restore`, and `--example <name>` copies a sample instead. An existing config is never overwritten; a rerun refreshes stale skill copies and the e2e entry of existing MCP files. See [COMPATIBILITY.md](COMPATIBILITY.md#coding-agents).

`e2e mcp` serves the project to a coding agent such as Claude Code, Cursor, or Codex over MCP (stdio). `e2e init` registers it; to do it by hand:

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

That is the shape of `.mcp.json` and `.cursor/mcp.json`. OpenCode takes `{ "mcp": { "e2e": { "type": "local", "command": ["e2e", "mcp"] } } }` in `opencode.json`. See the [coding agents guide](https://www.hardkoded.com/e2e-dotnet/coding-agents/) for setup and every tool.

The server has four fixed tools (`open_session`, `tools`, `call`, `close_session`) and serves the skill as the resources `e2e://guide` and `e2e://guide/<topic>`. `open_session` boots a Chromium browser on the config's target; `call` then observes, acts, fills a secret, locates, and takes a screenshot, with every secret value shown by name. Each action takes a node id from `observe` and answers with what changed on screen (added, changed, and removed lines) and the test line that repeats it, or with `No test line:` and why (for example `scroll`, or `press` without a target), so the agent writes the test while it walks the flow, and `test_lines` returns every line so far as a draft test body, with a `//` comment for an action without a line. A session ends after 30 minutes idle or 4 hours, and nothing it does is written to the replay cache. The flags are `--config`, `--target`, `--headed`, and `--max-sessions` (1 through 16, default 4). See [COMPATIBILITY.md](COMPATIBILITY.md#mcp-server).

### A verification skill for your app

The e2e skill teaches an agent the runner. It does not know how your app starts, which page proves a feature, or what is not a bug there. The `create-verification-skill` skill writes that as a project-local `.agents/skills/verify-<app>/` skill: how to start the app, a smoke test as the check, the two ways to drive it (a live `e2e mcp` session, a test), what evidence a proof keeps, and a feature map with a bug-bash goal per feature. Install it, then ask your agent for `/create-verification-skill`:

```bash
npx skills add hardkoded/e2e-dotnet --skill create-verification-skill
```

### Migrating an existing suite

The `migrate-to-e2e` skill moves a Playwright .NET, Selenium .NET, Appium, Cypress, Detox, Espresso, Maestro, or TesterArmy suite to e2e one slice per session, with the old suite running beside the new tests and a `MIGRATION.md` progress file. Install it, then ask your agent for `/migrate-to-e2e`:

```bash
npx skills add hardkoded/e2e-dotnet --skill migrate-to-e2e
```

### Using a desktop app

The `desktop-computer-use` skill lets an agent use a native app on your computer for you, such as "open the calculator and compute 12 × 34": it opens the app over `e2e mcp` with no project or config, reads its controls as text, and acts on them while your pointer and keyboard stay free in most apps. Install it, then ask your agent for `/desktop-computer-use`:

```bash
npx skills add hardkoded/e2e-dotnet --skill desktop-computer-use
```

See [the coding-agents page](docs-site/src/content/docs/coding-agents.mdx).

## Sample

The sample is a real end-to-end test of Ledger, a small personal finance demo in `samples/E2E.Sample/site/server.cs`. The config starts it with `dotnet run` on http://localhost:5199, so the tests need no network. It drives Chromium through `WebEngine`, which installs the browser on its first run. The app keeps its data in memory, so the tests only read it.

- `The_dashboard_links_to_the_transaction_register` uses locators only. It needs no model.
- `An_agent_filters_the_register_by_category` asks the agent to filter the register, then judges the result. It runs `claude-sonnet-5.5` on a GitHub Copilot plan and is in the `RealModel` category, which CI skips. A second passing run replays the filter without asking the model to act.

Sign in once with the GitHub CLI already logged in, then run the sample:

```bash
dotnet run --project src/E2E.Cli -- login github-copilot
dotnet test samples/E2E.Sample
```

To use an API key instead, change `agents.default` in `samples/E2E.Sample/e2e.config.json`, for example to `"provider": "openai", "model": "gpt-4.1-mini"` with `OPENAI_API_KEY` set.

[`samples/E2E.XUnit.V3.Sample`](https://github.com/hardkoded/e2e-dotnet/tree/main/samples/E2E.XUnit.V3.Sample) has the same two tests for xUnit v3. Run it with `dotnet test samples/E2E.XUnit.V3.Sample`. [`samples/E2E.TUnit.Sample`](https://github.com/hardkoded/e2e-dotnet/tree/main/samples/E2E.TUnit.Sample) has them for TUnit.

Runs are headless. To watch a run in a browser window, set `E2E_HEADLESS=0`, for example `E2E_HEADLESS=0 dotnet test samples/E2E.Sample`.

[`samples/TodoMvc`](https://github.com/hardkoded/e2e-dotnet/tree/main/samples/TodoMvc) ports Playwright's TodoMVC example to agent steps. Its README compares the two.

[`samples/MobileApp`](https://github.com/hardkoded/e2e-dotnet/tree/main/samples/MobileApp) is a small .NET MAUI app, and [`samples/MobileApp.E2ETests`](https://github.com/hardkoded/e2e-dotnet/tree/main/samples/MobileApp.E2ETests) drives it on an iOS simulator or Android emulator with `MobileEngine`. Its README lists the prerequisites (Node 22.12 or newer for agent-device) and the run commands.

## Tests

```bash
dotnet test E2E.slnx -c Release
```

Most unit tests use `DocumentEngine` and a scripted model. No test needs an API key. The Playwright tests install Chromium on the first launch, so the first run needs network access.

## What is in this port

| JavaScript | .NET |
| --- | --- |
| `e2e` test, expect, agent, cache, and `@e2e-dev/web` | `E2E` (`WebEngine`) |
| NUnit | `E2E.NUnit` (`E2ETest`) |
| xUnit v3 | `E2E.XUnit.V3` (`E2ETest`) |
| TUnit | `E2E.TUnit` (`E2ETest`) |
| none (.NET only) | `E2E.Mobile.NUnit`, `E2E.Mobile.XUnit.V3`, and `E2E.Mobile.TUnit` (`MobileAppTest`), a ready base class for a device test |
| `@e2e-dev/desktop` | `E2E.Desktop` (`DesktopEngine`), native macOS and Windows apps through the accessibility tree |
| none (.NET only) | `E2E.Desktop.NUnit`, `E2E.Desktop.XUnit.V3`, and `E2E.Desktop.TUnit` (`DesktopTest`), a ready base class for a desktop app test |
| none (.NET only) | `E2E.WinApp` (`WinAppEngine`), Windows desktop apps through Windows UI Automation |
| none (.NET only) | `E2E.WinApp.NUnit`, `E2E.WinApp.XUnit.V3`, and `E2E.WinApp.TUnit` (`WinAppTest`), a ready base class for a Windows app test |
| `apps/mobile-benchmark` | `apps/WinAppBenchmark`, the benchmark scenarios as a WinUI 3 app (Microsoft.UI.Reactor), and `apps/WinAppBenchmark.E2ETests`, its ported suites, for the Windows engine |
| `@e2e-dev/eas` | `E2E.Expo` (`ExpoSimulators`) |
| `@e2e-dev/github` (ported in part) | `E2E.GitHub` (`GitHubReporter`), the run as a pull request comment |
| `@e2e-dev/acp` | `E2E.Acp` (`AcpExecutor`), a step executor that runs every agent step and `explore` on Claude Code, Codex, or another coding agent over the Agent Client Protocol; the presets need Node |
| `@e2e-dev/decision` | `E2E.Decision`, ported in part: the decision-model abstraction, the decide call, the decision executor (`Executor.DecisionExecutor`), the decision test filter (`Filter.DecisionFilter`), and the OpenAI Decisions API model (`OpenAIDecisionModel`) |
| `@e2e-dev/kernel` | `E2E.Kernel` (`KernelProvider`), hosted browsers for `WebEngineOptions.Browser` |
| `@e2e-dev/revyl/web` | `E2E.Revyl` (`RevylBrowsers`), Revyl hosted Chrome for `WebEngineOptions.Browser` |
| `@e2e-dev/revyl` | `E2E.Revyl.Mobile` (`RevylDevices`), Revyl hosted iOS simulators and Android emulators for `MobileOptions.Provider` |
| `@e2e-dev/limrun` | `E2E.Limrun` (`LimrunSimulators`) |
| `@e2e-dev/browserstack` | `E2E.BrowserStack` (`BrowserStackDevices`), BrowserStack App Automate real devices; the shared lease helper (`@e2e-dev/mobile/lease`) is in `E2E.Mobile` |
| `@e2e-dev/testmu` | `E2E.TestMu.Mobile` (`TestMuDevices`), TestMu AI emulators, simulators, and real devices for `MobileOptions.Provider`; also a .NET-only Appium client, a preview |
| none (.NET only) | `E2E.Mobile.DevFlow` (`DevFlowAgents`), .NET MAUI apps through the MAUI DevFlow agent; preview |
| `@e2e-dev/testmu` (`testmuBrowsers()`, ported in part) | `E2E.TestMu` (`TestMuBrowsers`), hosted browsers for `WebEngineOptions.Browser` |
| `e2e login`, `e2e logout`, `e2e models`, `e2e guide`, `e2e mcp`, `e2e explore`, `e2e doctor`, `e2e-web install` (as `e2e install`) | `E2E.Cli` (the `e2e` .NET tool) |

`@e2e-dev/mobile` is ported in part (the snapshot model and the engine) as `E2E.Mobile`. The Expo Simulators, Limrun, and BrowserStack providers are their own packages, `E2E.Expo`, `E2E.Limrun`, and `E2E.BrowserStack`. `E2E.TestMu` ports upstream's `testmuBrowsers()` in part. The Kernel provider is its own package, `E2E.Kernel`, and so is Revyl's hosted Chrome, `E2E.Revyl`. `@e2e-dev/github` is `E2E.GitHub`, ported in part. Details are in [COMPATIBILITY.md](COMPATIBILITY.md).
