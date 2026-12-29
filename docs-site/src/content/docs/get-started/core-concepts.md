---
title: Core concepts
description: "Learn the three kinds of e2e test steps (agent goals, agent assertions, exact locators), when to use agentic or deterministic steps, and how to mix them."
sidebar:
  label: Core concepts
---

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

Each test checks one behavior with one goal: set up the starting state, act toward that goal, then assert the result at the end. Name a repeated locator or value with a `const` or a local, share setup with `[SetUp]`, a constructor, or a helper method, and use a small helper or page object when several tests drive the same screen, keeping outcome checks visible in the test. Keep a short, single-use `ActAsync` or `AssertAsync` instruction inline (or name a long one with a local), and pass test data in `Params`.

Always `await` every agent call, screen call, and `Expect`.

## Goals

`Agent.ActAsync` takes a natural-language instruction, performs the interactions needed to reach the goal, and throws if it can't. Use the field and button names shown on screen and specify the order when it matters (for example, filling shipping info, picking a delivery option, and placing the order).

Start with one call for the behavior under test. Split at a meaningful transition when the next step needs a known state (such as the payment page of a long checkout), when a long flow risks `MaxSteps` or `MaxModelCalls` budgets, or when a middle failure needs its own step boundary. Explain why the split is needed and wait for the intermediate screen state before continuing. Each call has its own budgets and can replay from its own recording.

```csharp
[Test]
public async Task Places_an_order_with_a_saved_card()
{
    await Screen.NavigateAsync("/checkout");

    // The saved card can load after the Payment heading appears.
    await Agent.ActAsync(
        "Fill the Shipping address with {address}, then choose Continue to payment.",
        new ActOptions { Params = new Dictionary<string, object?> { ["address"] = "12 Market Street" } }
    );
    await Screen.GetByRole("radio", "Test card").WaitForAsync();
    await Agent.ActAsync("Select the saved Test card and choose Place order.");

    await Expect.That(Screen.GetByText("Order confirmed")).ToBeVisibleAsync();
}
```

- **Wait after setup, assert at the end.** When setup uses `ActAsync`, end setup with a wait for the starting state, and check the final outcome in the assert block. If the test fails later, that wait also lets the [replay cache](/features/caching/) keep the setup goals.
- **Match the UI's wording.** Use the labels and terms that actually appear on screen.
- **Pass data in `Params`.** For a password, pass a `Secret` so the model never gets its value as text.

`E2ETest` starts a web engine session for each `[Test]`. Override `CreateEngineDefinition` with `DocumentEngine.Create(world)` when the test should not open a browser, or with a `WebEngine.Create(...)` whose `Connect` attaches to a remote Chromium over CDP (see [Recovering a CDP transport](/reference/web/#recovering-a-cdp-transport)), or whose `Browser` leases hosted browsers (see [Hosted browsers](/reference/web/#hosted-browsers)). An `ActAsync` whose replay checks pass is recorded; a later passing `assert`, `waitFor`, or locator `Expect` keeps its recording when the test fails later. The next run replays those actions and runs the checks with no model calls until the screen no longer matches. See [Self-healing tests](/features/caching/#self-healing-tests). In `read-write` mode, when the test ends, completed acts whose replay checks passed are written when the test passes or a later passing check confirmed them; an act that recorded or replayed but was not confirmed is evicted on a failure. A model outage leaves existing entries in place, unless a failure on the app implicated them too, and an `E2ETest` run whose cancellation token was cancelled writes and evicts nothing. A `Standalone` attempt that is disposed without completion still writes and evicts, even when its token was cancelled. `read-only` and `cache.strict` never write or evict. `[Retry]` calls the model for the later attempts, and they still record. Tests that never call the agent need no model. A judgment (`AssertAsync`, `WaitForAsync`, `ExtractAsync`) reads the text snapshot of the screen and where it is: the path on the app, or the whole address off it. The address is evidence only for a claim about the URL or route, and a `WaitForAsync` judges again when the address changes, unless `Vision = VisionMode.Only` withholds the tree. Pass `Vision = VisionMode.On` to show it a masked screenshot too, or `VisionMode.Only` for the screenshot alone, when the answer is in pixels. After a test fills a `Secret`, no pixels reach a model. Screenshots kept as artifacts stay on and mask secure fields only.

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
- The first attempt can replay. `[Retry]` attempts call the model and still record.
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
  "expect": { "timeout": 5000, "toPass": { "timeout": 0, "intervals": [100, 250, 500, 1000] }, "poll": { "intervals": [100, 250, 500, 1000] }, "toHaveScreenshot": { "threshold": 0.2 } },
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

The matcher defaults live under one `expect` key: `expect.timeout` is the default `Expect` deadline, `expect.toPass` sets the default `Timeout` and `Intervals` of `Expect.That(block).ToPassAsync()`: `timeout` is 0 through `2147483647` ms (0 leaves only the cancellation token to bound a block), and `intervals` is a non-empty list of positive whole milliseconds whose last entry repeats, and `expect.poll` sets the default `Intervals` of `Expect.Poll` the same way (default `[100, 250, 500, 1000]`). The older top-level spellings of the first two, `assertionTimeout` and `toPass`, still work; setting a default under both spellings is `INVALID_CONFIG`. A wrong shape, a bad value, or an unknown key is `INVALID_CONFIG` at load. A call's own options win. A call's own `Timeout` wins over `actionTimeout` and `expect.timeout`. A `Timeout` of `TimeSpan.Zero` on a locator action, `WaitForAsync`, an `Expect` matcher, `ToHaveScreenshotAsync`, `Screen.TreeAsync`, `Screen.DebugAsync`, `WebContext.GotoAsync`, `WaitForResponseAsync`, `WaitForRequestAsync`, `WaitForScreenAsync`, `WaitForDownloadAsync`, or `WaitForDownloadsAsync` sets no deadline of its own: the test timeout still bounds it. `Expect.Poll` with a zero `Timeout` polls until the cancellation token you pass ends, and without a token that can end it fails with `INVALID_CONFIG`. A negative `Timeout` is `INVALID_ARGUMENT` (`INVALID_CONFIG` from `Expect.Poll`, as is a zero or negative `Interval`). `Agent` calls take a positive `Timeout` only: zero or less is `INVALID_ARGUMENT`.

`expect.toHaveScreenshot` sets the tolerance and scale every `ToHaveScreenshotAsync` call starts from: `threshold` (0.2 by default), `scale` (`'css'` or `'device'`, default `'css'`), and `maxDiffPixels` and `maxDiffPixelRatio` (unset by default, so no pixel may differ; with both set, the smaller applies). `threshold` and `maxDiffPixelRatio` are numbers from 0 to 1, and `maxDiffPixels` is a whole number, 0 or more. A call's `Threshold` and `Scale` replace the config's. A call that sets `MaxDiffPixels` or `MaxDiffPixelRatio` uses neither of the config's. An invalid value or an unknown key is `INVALID_CONFIG` at load. The `expect` key stays out of the config digest, since how two images compare never changes what a step records.

There is no default model and no shared API key. `baseUrl` can point at any OpenAI-compatible server, including a local one. Tests without agent steps ignore it.

`credentials` declares accounts: `"credentials": { "admin": { "username": "admin@example.com", "password": "..." } }`. `E2E_USER_ADMIN_USERNAME` and `E2E_USER_ADMIN_PASSWORD` win over the config and may replace either field. The password is the secret `admin.password` (at least 6 characters) and is redacted like any secret; a `secrets` entry cannot take that name. While a test runs, `Credentials.User(name)` returns the account the config declares; a name the config does not declare reads the `E2E_USER_*` variables alone. `e2e explore` signs in with every configured account. `E2EConfig.Credentials` gives the resolved accounts. A password, or a `secrets` entry, may be a provider the code sets instead of a value: `config.WithCredential("admin", "admin@example.com", ct => Task.FromResult(totp.Now()))` or `config.WithSecretProvider("stripe-key", ct => vault.ReadAsync("stripe", ct))`. The runner asks it on every fill, after the authorization checks pass, and redacts what it returns from then on. A value under 6 code points fails the fill, and the variables above still win over a provider.

Every timeout in milliseconds (`timeout`, `launchTimeout`, `actionTimeout`, `expect.timeout` and its older spelling `assertionTimeout`, `cleanupTimeout`, an agent's `judgmentTimeout`) is a positive safe integer of at most `2147483647` (about 24 days). A larger one is `INVALID_CONFIG`: `timeout must be at most 2147483647 milliseconds, got 2147483648`.

`failOnSkippedFailure` (a boolean, false by default) and `maxDuration` (a positive integer of milliseconds, at most `2147483647`, unset by default) are accepted and checked as upstream does: `failOnSkippedFailure must be a boolean`, `maxDuration must be a positive safe integer of milliseconds, got ...`. The port has no runner, so it only carries them (`E2EConfig.FailOnSkippedFailure`, `E2EConfig.MaxDuration`); the test framework decides the exit code and when a run stops. Neither changes the replay cache.

`ignoreSnapshots` (a boolean, false by default; `ignoreSnapshots must be a boolean` otherwise) passes every `Expect.That(...).ToHaveScreenshotAsync()` without comparing, for a machine with no stored screenshots of its own, such as a Mac when CI stores Linux ones. The matcher still checks its arguments, then passes without reading the screen or a stored screenshot, and `.Not` passes too. It writes nothing, with `E2E_UPDATE_SNAPSHOTS=1` too. The step stays in the report, labeled `<subject> vs <name>.png (ignored)`, and it verifies like the pass it stands for: when a later step fails in the same attempt, an `ActAsync` recording made before the skipped comparison is still saved. `E2E_IGNORE_SNAPSHOTS=1` (upstream's `--ignore-snapshots`) turns it on for one run, and no variable turns it off. A fixture can override `IgnoreSnapshots`, and `E2EConfig.IgnoreSnapshots` holds the value. It does not change the replay cache digest. `E2E_SINCE_LAST_RUN=1` (upstream's `--since-last-run`) keeps the passes of such a run apart from those of a run that compares them.

A device test declares its app on the target, `"targets": [{ "platform": "ios", "app": { "bundleId": "com.example.app", "appPath": "build/App.app" } }]`, and derives from `MobileAppTest` of `E2E.Mobile.NUnit`, `E2E.Mobile.XUnit.V3`, or `E2E.Mobile.TUnit`.

An engine built in code replaces the platform's: `config.WithTarget(name, handle)` puts an `EngineHandle` in the target of that name (it keeps that target's app; its platform is the handle's). `EngineHandleAdapter.ToHandle(engine)` makes the handle of an in-tree `IEngine`: config load checks the app against what it declares. The runner and `E2EFixture` drive a handle target; explore, mcp, and doctor drive one as it is (doctor runs its `Doctor` hook), and `Launch.LaunchAsync` takes it as its first argument too. A run checks every secret the engine's options hold against `secrets` at load, in every target, so a typo fails with the nearest name, and the engine's name, version, platform, and capabilities enter the config digest.

`targets` may list several entries. Each has a unique `name`, which defaults to its platform. A fixture, `e2e mcp`, and `e2e explore` that need one target of several name it: set `E2E_TARGET` (upstream's `e2e run --target`, one name), override `E2EFixture.TargetName`, or pass `--target`. Without a name, an MCP session fails with `TARGET_REQUIRED`, and `e2e explore` takes the first target.

`trace` and `video` choose which attempts record: `off`, `on`, `retain-on-failure`, `on-first-retry`, or `on-all-retries`. They go at the config root or on the target, and `E2E_TRACE` and `E2E_VIDEO` replace them for one run. The defaults are `retain-on-failure` and `off`. The port records `video` on the web engine and writes a trace page, `trace.md`, for each attempt that keeps one (see [Trace page](/features/caching/#trace-page) and [Video](/features/video/#video)).

`E2E_DEBUG=1` (or `true`) is the port's `--debug`. Each test then writes a table of its phase timings (`session.launch`, `test.body`, `session.close`, `agent.observe`, `agent.model`, `agent.action`) to stderr when it ends, then a table with one row per agent step (time, model calls, tokens in and out, cache share, cost), and keeps the transcript of each agent step. See [COMPATIBILITY.md](/compatibility/#debug).

`E2E_AGENT=<name>` is the port's `--agent`: the agent that calls use when neither the call nor the test (`[Agent("name")]` on a class or method) names one. See [COMPATIBILITY.md](/compatibility/#agents).

`E2E_AI_TRACE=1` (or `true`) is the port's `--ai-trace`. Each test then records every model call, and the test process writes them to `.e2e/ai-trace-<process id>.json` as local OTLP JSON that Jaeger and other OpenTelemetry backends read. See [COMPATIBILITY.md](/compatibility/#ai-trace).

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
| `chatgpt`, `copilot`, `grok`, `opencode-console` | The stored login | [Subscriptions](/features/signing-in/#subscriptions) |

An `apiKeyEnv` you set wins over the provider's default, so remove it when you switch providers. Otherwise the client reads the old variable, sends no key, and the provider answers 401.

`anthropic` needs a key scoped to a workspace (`sk-ant-api03-...`). A user key (`sk-ant-usr-...`) fails with a 400 that asks for an `anthropic-workspace-id` header, and the config cannot send one.

Claude Opus 5.5, Sonnet 5.5, and Fable 5.1 bind each thinking block to the system prompt, the tool list, and the messages before it, and can reject a request that replays the block after one changed. An agent step keeps its prompt fixed, and once it rewrites an earlier message (an executor's `PrepareMessages` changed it, or the history was shrunk after a context overflow) it stops sending the thinking from that message on. Its forced conclusion turn offers only `complete_step`, so it stops sending the earlier thinking then too. The step's turns note it.

In code, `ModelProviders` builds the same clients (`ModelProviders.Anthropic("claude-sonnet-5")`), and `AnthropicModel`, `GoogleModel`, `BedrockModel`, `OpenAiResponsesModel`, and `OpenAiCompatibleModel` take full options.

An agent entry also takes `judge` (the model id for `assert`, `waitFor`, and `extract`; an `AssertAsync` with `Explore = true` uses `model` instead), `system`, `context`, `maxSteps`, `maxModelCalls`, `judgmentTimeout`, `maxObservationBytes` (the most bytes of the screen one model request carries, 1024 through 16777216, 262144 by default), `maxInputTokens` (the input one model request may carry, 1 through 1000000, 64000 by default; a dense screen is cut to fit under it), `maxContextBytes` (the bytes `context` may take, 1024 through 65536, 16384 by default; a context that leaves the screen no room under `maxInputTokens` fails the config load), and `providerOptions`. `agents` can name more agents than `default`; a call picks one with its `Agent` option, such as `new ActOptions { Agent = "careful" }`. Project tools written as code (`AgentTools` on the fixture) are not config keys; see topic `agent`. A config can declare a project tool as a command, with `tools` in the agents entry. A command tool is an entry of `tools` in the agents entry: `{ "description": ..., "mutates": false, "command": ["program", "arg"], "inputSchema": {...}, "platforms": ["web"] }`. The tool runs the command in the project root with the model's input as JSON on stdin, answers what the command wrote on stdout, and fails the call when it exits with a code other than 0 or runs past two minutes. What it writes on stderr is printed on the server's stderr, with the config's secrets redacted. `e2e mcp` serves it beside the session's own tools. So is a custom executor (`AgentExecutor` on the fixture, `AgentOptions.Executor`), which replaces the built-in agent for `act` and `assert` with a `ToolLoop` of your own tools (the built-in actions are `AgentTools.CreateGrammarTools`) or your own `IStepExecutor`; see topic `agent`. So is the artifact store (`ArtifactStore` on the fixture, or `E2EConfig.WithArtifactStore`): an `IArtifactStore` receives every artifact an attempt registers, a download or a video, as it is produced, with its bytes, digest, redaction label, and the run, test, attempt, and step it belongs to, and the reference it returns is recorded as the artifact's `ref`. A store that throws leaves the record with its local path and no `ref`; the run does not fail. See topic `setup`.

`ActOptions.OnAction` runs after each action of an `act`, replayed ones included, once the screen settles. Its `ActionEvent` has `Index`, `Action`, `Summary` (the prose the trace stores for the action, so the event, the trace and a replay hand-off notice read the same text), `Source`, and `ActionName` (an enum; `Tool` for a mutating project tool, with `ToolName`; `DismissKeyboard` for a keyboard hidden by the agent on a device; `Resize` for a viewport the agent resized with `resize_viewport`). A point action arrives as a `TapAtActionEvent` or `HoverAtActionEvent` with `Point`, a `DragAtActionEvent` or `SwipeAtActionEvent` with `From` and `To`. Points are in the space of `Screen.TapAtAsync` and `BoundingBox`, rounded and clamped to the viewport, and a replay reports the points it dispatches on the current screen. Mobile engines have no `hoverAt` or `dragAt`; a swipe between two points is `SwipeAt` there.

```csharp
await Agent.ActAsync("move the pin to Warsaw", new ActOptions
{
    OnAction = e =>
    {
        if (e is DragAtActionEvent drag) Console.WriteLine($"{drag.From} -> {drag.To}");
        return Task.CompletedTask;
    },
});
```

`ActOptions.OnBeforeAction` runs before each action, replayed ones included, with a `BeforeActionEvent` (`Index`, the same one that action's `OnAction` event gets, and `Source`). Use it to capture the screen an action started on. The step waits for it, and it does not wait for the screen to settle first. If it throws, the step fails before the action runs, with a message that starts with `agent.act onBeforeAction failed`. An action can still fail after it, with no `OnAction` call.

```csharp
await Agent.ActAsync("open settings and turn on dark mode", new ActOptions
{
    OnBeforeAction = async e =>
    {
        await Screen.ScreenshotAsync($"before {e.Index}");
    },
});
```

Exploring an app is covered in [Explore and bug bash](/docs/explore/), and the package map stays on [the guide](/guide/#packages). The repository sample is [`samples/E2E.Sample`](https://github.com/hardkoded/e2e-dotnet/tree/main/samples/E2E.Sample).

## Agentic or deterministic

Agentic testing lets you describe what a user wants to do and what the screen
should show in natural language. The agent picks the actions and checks the
outcome, so you don't spend time maintaining selectors when the UI changes.

Deterministic testing spells out every interaction and assertion in code.
Both test user outcomes, and e2e lets you mix them freely in the same test.

### When to use agentic tests?

Use agentic tests when UI changes keep forcing you to update selectors
in your tests. They also suit flows that take many interactions but are
easy to describe in plain English, such as filling out and submitting a form.

`Agent.ActAsync` lets you describe a user intention, such as applying a
discount code. The agent figures out which controls to use and what to do.
`Agent.AssertAsync` checks whether the screen shows the result you describe,
such as a discount applied to the total.

For example, inside a test on `E2ETest`, which provides `App` and `Agent`:

```csharp
await Screen.NavigateAsync("/checkout");
await Agent.ActAsync("apply the discount code SUMMER");
await Agent.AssertAsync("the checkout shows code SUMMER applied with a 10% discount");
```

You don't need to name the discount field, the button that applies it,
or the element that shows the result.

Tests tied to CSS classes or test IDs need edits when those identifiers
change. Move a button or redesign a form, and the agent can still carry
out the user's intention using what's on screen.

Agentic tests enable monitoring with real data on staging or production
without seeding deterministic data, because agents adapt to your app.
Use a test account there: the model sees what's on screen. See
[Core concepts](#a-test) for what a judgment reads and
how `Secret` values are kept from a model.

For a complex flow, describe the steps toward one outcome in plain
English. See [Goals](#goals) for when to
split the flow into calls and wait for an intermediate state. A passing
`ActAsync` step records checks that prove it worked and replays cleanly (see
[Caching & self-healing](/features/caching/)).

### When to use agentic assertions?

Agentic assertions are useful when several wordings or layouts would
satisfy the same requirement. For example, a validation message can
explain what's wrong without matching one exact sentence:

```csharp
await Agent.AssertAsync("the error message explains that an email address is required");
```

For a visual check, set `Vision = VisionMode.On` so the model also sees a screenshot:

```csharp
await Agent.AssertAsync("the chart trends upward", new AssertOptions { Vision = VisionMode.On });
```

The agent's observation shows a frame from another site, such as a hosted card field, as an `iframe` node with no content. To judge that content, use `Vision = VisionMode.On` (or `Only`), and reach it with script steps through `screen.FrameLocator`. See [Working with the browser](/reference/web/#framelocator).

`Agent.AssertAsync` checks the current screen and fails if the statement is
false or the evidence is insufficient. When the evidence may be below the fold,
pass `Explore = true` and the assertion can scroll the screen, with read-only
tools and bounded budgets, before it judges. Use `Agent.WaitForAsync` when the UI
still needs time to reach the expected state. See
[Core concepts](#a-test) for how a judgment reads the screen.

### When to use deterministic tests?

Use locators for low-level mechanics that are themselves under test (such as
an empty submission, a keyboard shortcut, or a drag offset), sign-in setup
tests, or projects that run without a model. You specify each field and button
in code, as in this discount test:

```csharp
await Screen.NavigateAsync("/checkout");
await Screen.GetByLabel("Discount code").FillAsync("SUMMER");
await Screen.GetByRole("button", "Apply").TapAsync();
await Expect.That(Screen.GetByRole("status")).ToHaveTextAsync("10% off");
```

These actions and checks make no model calls. Prefer roles and labels so
the test refers to controls the user recognizes. Deterministic tests don't
have to depend on CSS classes or test IDs.

Use deterministic assertions when you can express the expected result
as an exact value, count, or state. They check it without model judgment.
If a validation message must use specific wording, check that text with
`Expect`.

### Combine agentic with deterministic tests

Choose actions and assertions independently. You can let the agent find
its way through a changing UI, then check an exact value with `Expect`:

```csharp
await Agent.ActAsync("apply the discount code SUMMER");
await Expect.That(Screen.GetByRole("status")).ToHaveTextAsync("10% off");
```

You can also use locators to fill and submit a form, then use
`Agent.AssertAsync` to check whether its validation message explains the problem.

Adaptation follows the goal you write. A vague instruction can allow a
result you didn't intend. If a specific path matters, name it in the goal
or use locators for those actions. An `Expect` after `Agent.ActAsync` catches
a goal that passed the wrong way.

Model calls add latency, cost, and occasional mistakes. The
[replay cache](/features/caching/) can skip model calls for recorded
`Agent.ActAsync` actions and `Agent.AssertAsync` checks on an unchanged
screen. When the UI changes and a recording or check no longer matches, the
agent steps in to adapt unless you enable `cache.strict`. See
[Self-healing tests](/features/caching/#self-healing-tests).

#

- [Core concepts](#a-test): see a test that mixes agent steps and locator checks, and how config names the app and the model.
- [Self-healing tests](/features/caching/#self-healing-tests): see how an agent recovers when a recorded flow changes.
