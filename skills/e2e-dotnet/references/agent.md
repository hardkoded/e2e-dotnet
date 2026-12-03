# Agent steps

A `Full reference: <page>.` line names a page of the docs site: read it only
when you need an option, matcher, or code this file does not show. See
SKILL.md for where those pages live.

`Agent` is a fixture member like `Screen` and the main way a test drives the
app. Each call is one bounded invocation: a fresh redacted observation, a
deadline, a model-call budget, and no shared transcript. A test with no agent
step makes no model calls and needs no model in the config.

## Contents

- Configure a model
- ActAsync: one goal per test
- AssertAsync, WaitForAsync, ExtractAsync: one question
- Write instructions the model can execute
- What the model sees
- Budgets and cost
- The replay cache
- Make the agent yours
- Project tools
- Custom executors
- In CI

## Configure a model

Set `provider` and `model` under `agents.default` (topic `setup` lists the
providers and their logins):

```json
{
  "targets": [{ "platform": "web", "app": { "url": "http://127.0.0.1:3000" } }],
  "agents": { "default": { "provider": "copilot", "model": "claude-sonnet-5.5" } }
}
```

- An agents entry never inherits from `default`. Besides `provider` and
  `model` it takes `judge`, `baseUrl`, `apiKeyEnv`, `system`, `context`,
  `maxSteps`, `maxModelCalls`, `judgmentTimeout`, `maxObservationBytes`,
  `maxInputTokens`, `maxContextBytes`, `providerOptions`, and `tools`.
- `model` drives `ActAsync`. Judgments use `judge` when set, else `model`. An
  exploring `AssertAsync` (`Explore = true`) uses `model` even when `judge` is set.
- `context` is what the app calls things, sent to every model call, judges
  included. `system` is how the acting agent works; judges never see it.
  `[AgentContext("...")]` on a class or a method adds facts only that test
  knows; it reaches the judges too, so keep instructions out of it.
- No model and no replay that finishes the step is `MODEL_UNAVAILABLE`, and so
  is a model GitHub Copilot does not serve to the account, at the first call.
  Auth failures surface on the first model call as `MODEL_PROVIDER_FAILED`.
- A dense screen is cut to `maxObservationBytes` and `maxInputTokens`, and
  `maxContextBytes` caps `context` (topic: docs/features/agent-budgets.md).
- `tools` declares project tools as commands (the command runs in the project
  root, the model's input is JSON on stdin, stdout is the answer, a non-zero
  exit or two minutes fails the call). Tools written as code are `AgentTools`
  (see "Project tools").
- In code, `ModelProviders` and `Subscriptions` build the same clients, and a
  fixture can override `CreateModel()` and `CreateJudge()`.

A custom `IAgentModel` follows these rules:

- It reads each `ModelMessage.Images` of a `user` turn (`ModelImage`: `Data`,
  `MediaType`, `Width`, `Height`). The agent sends none yet.
- A judgment sets `ModelRequest.Schema` (and `SchemaName`) and offers no tools:
  ask the provider for that JSON schema as structured output and return the one
  JSON object as `ModelResponse.Content`.
- The act loop sets `ModelRequest.ToolChoice` (`Auto`, `Required`, or
  `Tool(name)`) on every turn; null means `Auto`. When a model answers a forced
  choice with an HTTP 4xx naming `tool_choice`, answers a forced turn in prose,
  or returns the `toolChoice` warning (`ModelWarning` `Type` `unsupported`), the
  loop retries with `Auto`. A refusal that names the model (`not supported for
  this model`, `only auto is supported`) starts every later step on that model
  in `Auto`; any other refusal, prose reply, or warning does so only for steps
  with the same `ProviderOptions` (or none), so an agent with other options keeps
  the forced tool call (Claude refuses forced tool use under manual thinking). A
  custom model that fails a forced choice should say so in its message.
- It reports tokens, cache tokens, and cost in `ModelResponse.Usage`; a
  missing side marks `tokenAccounting` as `adapter-upper-bound`.

Full reference: docs/get-started/core-concepts.md, docs/api/E2E/AgentConfig.md, docs/api/E2E/ModelRequest.md.

### Choose an agent

Tests use `agents.default`. Pin another to a test or a class, or name one on
a call. The closest setting wins: the call, then the method, then the class
(a nested class after its enclosing class), then the run.

```csharp
[Agent("buyer")]
public class CheckoutTests : E2ETest
{
    [Test]
    public async Task PaysForOneItem() { /* acts as buyer */ }

    [Test]
    public async Task ReordersAndTheAdminApproves()
    {
        await Agent.ActAsync("reorder the most recent order");
        await Agent.ActAsync("approve the pending reorder", new ActOptions { Agent = "admin" });
    }
}
```

`E2E_AGENT=thorough dotnet test` sets the run's agent for tests that pin none.
It takes one name; a pin is never replaced. An unknown name is
`INVALID_ARGUMENT`, naming the configured agents. There is no list of agents
that runs one test once per persona. Each agent records its own replay
entries, keyed by its name and context.

Every prompt of the built-in agent and the judges carries the test's title,
such as `Test: Billing.UpgradeTests.Upgrades_the_tier` under NUnit or xUnit
(the test's full name, `CacheTitle`); under `e2e explore` it is the goal. Name
a test for what it covers, not for the verdict you expect. A custom executor
reads the title from `context.Attempt.TitlePath`.

Full reference: docs/api/E2E/AgentAttribute.md, docs/api/E2E/AgentContextAttribute.md, docs/reference/environment.mdx.

## ActAsync: one goal per test

```csharp
await Agent.ActAsync("add a todo named \"Buy milk\"");
await Expect.That(Screen.GetByRole("listitem", "Buy milk")).ToBeVisibleAsync();

var member = Credentials.User("member");
await Agent.ActAsync("sign in with the given credentials", new ActOptions
{
    Params = new Dictionary<string, object?>
    {
        ["username"] = member.Username,
        ["password"] = member.Password, // a Secret: the model sees its name, the runner fills the field
    },
});
```

`ActAsync(instruction, options?)` runs a multi-action flow to a verdict. A
pass returns an `ActResult` with `Summary`, `ModelCalls`, `Actions`, and
`Cache`. A failed or blocked verdict throws an `AgentException` whose `Message`
reads `agent.act failed: <summary>` or `agent.act blocked: <summary>` and whose
`Code` says why: `ACTION_FAILED` (the product failed), `STEP_BUDGET_EXHAUSTED`
/ `STEP_TIMEOUT` / `CONTEXT_OVERFLOW` (out of room), `POLICY_DENIED` and the
`AUTH_*` / `*_UNAVAILABLE` codes (blocked from outside, `Blocked` is true),
`STEP_NO_CONCLUSION` (the turns ran out without `complete_step`),
`MODEL_OUTPUT_INVALID` / `MODEL_REFUSED` (the model).

Full reference: docs/reference/errors.mdx.

`ActOptions`:

- `Params`: values the instruction names as `{placeholders}`. The runner fills
  a `Secret`, at any depth. Wrap a run-unique value in `Values.Unique(...)` so
  the replay cache still hits on the next run; it cannot contain `{{param:`,
  and a step is not recorded when a `Values.Unique` value equals another param
  (`Cache.NotRecorded` `param-collision`).
- `Timeout`: 30 s by default (`StepTimeout` on the fixture).
- `MaxSteps` and `MaxModelCalls` (default 25 each) may only lower the agent's
  limits, else `INVALID_ARGUMENT`.
- `Agent`: the named agent that runs the step.
- `OnAction` (after each action settles) and `OnBeforeAction` (before each
  action), replayed actions included. The step waits for the hook and its time
  counts toward `Timeout`. Observe, never drive the app; a throw fails the step
  (`agent.act onAction failed` / `onBeforeAction failed`), and a check inside a
  hook never confirms the step's recording. Match `TapAtActionEvent`,
  `HoverAtActionEvent`, or `DragAtActionEvent` for a point action's details.
- No `Schema` (use `ExtractAsync`) and no `Vision`: the model decides when it
  needs pixels.

Full reference: docs/api/E2E/ActOptions.md, docs/api/E2E/ActionEvent.md, docs/api/E2E/BeforeActionEvent.md.

Name the target as the screen names it; the agent picks the verb from its
tools: `observe`, `tap`, `double_tap`, `long_press`, `right_click`, `hover`,
`drag`, `type`, `type_secret` (a `Secret` from `Params`, by name), `press`,
`select`, `check`, `upload`, `scroll`, `scroll_to`, `navigate`, `back`,
`resize_viewport`, `switch_tab`, `close_tab`, `dismiss_keyboard`,
`screenshot`, the point tools (`tap_at`, `hover_at`, `drag_at`, `type_at`,
`press_at`, `select_at`), and `complete_step`.

- A tool exists only when the engine declares its verb (a device engine has no
  `select`, `resize_viewport` needs `EngineCapabilities.Resize`, `upload` needs
  `Upload`, and so on). A step that needs a verb its engine lacks is
  `AUTOMATION_UNSUPPORTED`: do that part with `Screen` actions instead.
- `check` takes `checked` (default true). There is no `uncheck` or `clear`
  tool: `type` an empty value into the field to clear it.
- `press` takes `times`, 1 to 20: the first press goes to the node, the rest
  to whatever has focus.
- `upload` takes project-relative paths. A path outside the project root, a
  hidden file or directory (`.env`, `.git`, `.e2e`) is `POLICY_DENIED`; a
  missing file, a directory, an empty list, or more than 16 files is
  `INVALID_ARGUMENT`. `sample:photo.png`, `sample:photo.jpg`,
  `sample:document.pdf`, `sample:notes.txt`, `sample:table.csv`, and
  `sample:empty.txt` name e2e's own sample files.
- `resize_viewport {width, height}` takes CSS pixels, 200 to 4096 per side;
  take a `screenshot` to check the layout itself.
- A tab the app opens stays in the background; the action's result says so,
  and `switch_tab {tab}` / `close_tab {tab}` take the number (from 1, in the
  order the tabs opened). The last open tab stays open.
- `tap`, `double_tap`, and `right_click` take `modifiers` (`Shift`, `Control`,
  `Alt`, `Meta`, `ControlOrMeta`) on an engine with
  `EngineCapabilities.TapModifiers`.
- `type_secret` fills any editable field with a declared secret; a password
  secret needs a password field. A secret the step did not declare fills
  nothing (`POLICY_DENIED`).
- A control that commits something (save, submit, delete) is pressed once per
  commit the step asks for. This is a model instruction, not a limit the tool
  enforces. A silent save can end the step as `failed`: say how to check it
  ("save the product, then confirm it appears in the product list").

Full reference: docs/get-started/web.mdx, docs/reference/engine.mdx, docs/api/E2E/DefaultAgent.md.

## AssertAsync, WaitForAsync, ExtractAsync: one question

```csharp
await Agent.AssertAsync("the dashboard shows a trial badge"); // one look, one judgment

await Agent.WaitForAsync("the export finished and a download link appeared", new WaitForOptions
{
    Timeout = TimeSpan.FromMinutes(2),
});

var data = await Agent.ExtractAsync<TodoSummary>("every todo title and how many remain");
Assert.That(data.Titles, Does.Contain("Buy milk"));

public sealed record TodoSummary(IReadOnlyList<string> Titles, int Remaining);
```

- `AssertAsync` does not poll. False is `ASSERTION_FAILED` with the model's
  explanation. Too little on screen is `ASSERTION_INCONCLUSIVE`, also a
  failure, so reach the right screen first and ask about what is visible.
- Judgments see the statement, its `Params`, the agent's context, the test
  title, and the current screen, never prior steps. The judge answers
  `holds`, `fails`, or `inconclusive` in one `agent-judgment-2` JSON object;
  an answer outside that grammar gets one repair round, then
  `MODEL_OUTPUT_INVALID`.
- `AssertAsync` and `WaitForAsync` take `Params` like `ActAsync`, and the
  statement refers to a value as `{name}`. The judge sees a `Secret` by name
  only, so check a secret's value with a locator assertion.
- A value shown in several places must agree everywhere. Name the one you
  mean (`"the order summary total is $42.00"`) when only it matters.
- `Vision`: `VisionMode.Off` (default) is the text snapshot, `On` adds a
  masked screenshot, `Only` sends the screenshot alone (an overlay, a broken
  layout, a chart). A `Secret` fill does not turn the screenshot off: pixels
  still reach the model with secure fields masked, so a secret the app shows
  outside a secure field reaches the provider. `Only` fails with
  `POLICY_DENIED` when the engine captures no pixels or masks fewer regions
  than the snapshot has secure fields.
- `WaitForAsync` judges when the screen or its location changes, up to
  `Timeout` (default `judgmentTimeout`, 30 s), then `STEP_TIMEOUT`. It needs a
  model (or a custom executor that answers it itself, `IStepExecutor.Answers`), is never cached, and spends judgments
  every run; raise `Interval` (default 3 s) for a screen that keeps changing.
  It waits for content that loads after the step, which `AssertAsync` (one
  look) does not.
- `ExtractAsync<T>`: the type is the schema; the answer must deserialize into
  `T`. Data the screen does not show is `ASSERTION_INCONCLUSIVE`, never `""`
  or `0`; to accept absence, make the member nullable and ask for it
  (`"the phone, or null when none is shown"`).
- A frame from another site (a hosted card field) is an empty `iframe` node:
  script steps there with `Browser.FrameLocator`, and judge it with
  `Vision = VisionMode.On`. An act whose only change is inside that frame
  records no replay (`no-change`).
- `AssertAsync` keeps a redacted screenshot under
  `.e2e/results/<result>/attempt-<n>/screenshots/`, named by
  `AgentException.Screenshot` on a failure. `AssertOptions.Screenshot = false`
  keeps none.
- `Explore = true` on `AssertAsync` lets it scroll the current screen and
  combine viewports (a list that fits a tablet but scrolls on a phone). It
  offers `observe`, `scroll`, `scroll_to`, and read-only project tools, and
  rejects other actions with `POLICY_DENIED`. Defaults are 10 scroll actions
  and 6 model calls, capped at the agent's limits; `MaxSteps` or
  `MaxModelCalls` without `Explore` is `INVALID_ARGUMENT`. Insufficient
  evidence is `ASSERTION_INCONCLUSIVE`. Use `WaitForAsync` for a condition that
  changes over time.
- Never sleep for a fixed time to let the app settle; use
  `WaitForAsync` (or `Expect.Poll` for off-screen state).

Full reference: docs/features/assertions.md, docs/api/E2E/AssertOptions.md, docs/api/E2E/WaitForOptions.md, docs/api/E2E/ExtractOptions.md.

## Write instructions the model can execute

- Give each test one behavior and one goal. An `ActAsync` instruction can
  give several steps toward that goal. Name the fields, options, and
  buttons the test depends on. Specify the order when it matters. Use the
  words on screen: `"open the Billing tab"`, not `"upgrade"`.
- Keep arrange actions focused on the starting state. Wait for that
  state before acting on the behavior under test.
- Start with one call for the act block. Split at a meaningful screen
  transition when the next step needs a known state, when a long flow
  would risk the `MaxSteps` or `MaxModelCalls` budget, or when a failure
  in the middle needs its own step boundary. Explain why, then wait for
  the intermediate screen state. Each call has its own recording and
  budgets within the test timeout. Verify the complete path together.

```csharp
[Test]
public async Task Places_an_order_with_a_saved_card()
{
    await App.OpenAsync("/checkout");

    // The saved card can load after the Payment heading appears.
    await Agent.ActAsync("Fill the Shipping address with {address}, then choose Continue to payment.", new ActOptions
    {
        Params = new Dictionary<string, object?> { ["address"] = "12 Market Street" },
    });
    await Screen.GetByRole("radio", "Test card").WaitForAsync();
    await Agent.ActAsync("Select the saved Test card and choose Place order.");

    await Expect.That(Screen.GetByText("Order confirmed")).ToBeVisibleAsync();
}
```

- Put test data in `Params` and use placeholders, never pasted values.
- Leave routine waiting, scrolling, and retries to the runner.
- End the test with a check of the outcome. A passing locator or engine
  matcher, `AssertAsync`, or wait confirms every `ActAsync` before it, which
  lets the cache record them; close an arrange block of `ActAsync` goals
  with a wait for its state, so a failure later in the test keeps them
  recorded:

```csharp
await Agent.ActAsync("create a workspace named \"Atlas\" on the Pro plan");

await Expect.That(Screen.GetByRole("status")).ToHaveTextAsync("Created \"Atlas\" on the Pro plan");
```

Off-screen state (a database row) can land after `ActAsync` returns; use
`Expect.Poll` on the read instead of a sleep.

## What the model sees

A redacted text snapshot of the screen (roles, names, text, states), and
your `context`. Never raw HTML, cookies, headers, environment values, or a
`Secret`'s value; password fields are masked. A line lists a node's `testid`,
a link's `href`, and the `placeholder` of a field with no name. An `href` on
the app's origin shows as its path, any other as the whole URL reduced to
origin and path (`?…`, `#…`, `data:…` for what was dropped), so a token in a
link's query or fragment never reaches the model (one in the path of an
app-origin link does, unless it is a registered secret); `GetAttributeAsync("href")` still reads the
whole value. The text selected in the focused field is listed as
`selection="..."` when the engine reports one; a secure field or a field
holding a registered secret has none. Nothing the model returns runs as code
or selectors: the runner validates every tool call first.

Pixels reach `act` through its `screenshot` and point tools, an opening
screenshot when the screen lists no interactive node (a canvas), and a
screenshot when the engine's tree capture times out (`ObserveOptions.PixelFallback`;
that step works from pixels alone and is not cached; with no masked screenshot
to replace the tree it ends `POLICY_DENIED`). A judgment gets pixels only with
`Vision`. Once the model has taken a screenshot, every later action in the step
answers with a fresh one; secure fields are masked, and an engine that masks
fewer regions than the screen has secure fields gets none. The step report
carries `visionInput` and `pixelBytes`. The point tools act at a point of the
latest screenshot, given in that image's pixels; they are for a target the
screen does not list.

The loop guards against stuck steps: three failed calls in a row add a notice
to change approach, five leave only `complete_step`; 6 consecutive `observe` or
`screenshot` looks without a change add a notice and 10 end the step.

Full reference: docs/api/E2E/DefaultAgent.md, docs/get-started/web.mdx, docs/reference/security.mdx.

## Budgets and cost

| Call | Model calls | Default timeout |
| --- | ---: | --- |
| `ActAsync` | up to `maxModelCalls` (25) | 30 s |
| `AssertAsync` without exploration | 2 | 30 s |
| `AssertAsync` with `Explore` | min(6, configured limit), plus up to min(10, configured limit) actions | 30 s |
| `ExtractAsync` | 2 | 30 s |
| `WaitForAsync` | up to `maxModelCalls` (25) | 30 s |

Slow model calls: raise `Timeout` on the call or the fixture's
`StepTimeout` for acts, `judgmentTimeout` for judgments, and `actionTimeout`
for slow UI. `STEP_TIMEOUT` and `STEP_BUDGET_EXHAUSTED` fail the test;
smaller goals help.

A request the provider refuses as too large ends a judgment with
`CONTEXT_OVERFLOW`; `ActAsync` retries once with a shrunk history.
Full reference: docs/features/agent-budgets.md.

## The replay cache

A passing `ActAsync` saves its actions once a later check verifies the
outcome. The next run replays them with no model call, and the live agent
continues from the current screen when the app no longer matches.
`AssertAsync`, `WaitForAsync`, and `ExtractAsync` always run live.

- On by default (`read-write`), `read-only` in CI, off with
  `"cache": { "mode": "off" }` (or `E2E_NO_CACHE=1`). Entries live in
  `.e2e/cache/`; deleting the directory only slows the next run. A cache of
  your own is an `IStepCache` set with `E2EConfig.WithCacheStore(store)`.
- An entry is written only after a later locator expectation or engine
  matcher, `AssertAsync`, `WaitForAsync`, or `locator.WaitForAsync` passes, so
  an unchecked act never replays. A plain-value `Assert.That`, `Expect.Poll`,
  `ExtractAsync`, another `ActAsync`, or the test passing confirms nothing.
- The key holds the test and its class, the instruction and params, the
  agent, and its `context`: renaming a test or class or rewording a goal
  records it again. Changing the model still hits the entry. To judge a new
  model, record again without the cache. `ActResult.Cache.Reason` says why a
  replay missed (`no-entry`, `target-not-found`, `target-ambiguous`,
  `end-mismatch`, `gap`, `truncated`, ...).
- A step that changes nothing on screen or in the route records nothing and
  runs live every run. A `gap` (a mutating project tool, or a typed value the
  agent read off the screen) is replayed up to the gap, then runs live. A
  `truncated` recording (over 50 actions, a typed value over 4,096 characters
  or holding a registered secret, or a control with no usable description)
  never replays: split the step, or pass the secret as a `Secret`.
- The trace page says what became of a step's recording (`recording saved`,
  `recording kept`, `recording not saved: no check passed after this step`,
  `recording deleted ...`, `nothing recorded: ...`).
- While you fix a test, keep the cache on so confirmed goals replay (topic
  `debugging`, "Rerunning a test while you fix it"). Use `"cache": { "mode":
  "off" }` to rule out a stale replay (topic `debugging`, "Tools") and for
  one live run once the test passes.
- Only the first attempt replays, except under `cache.strict`, where a retry
  replays too. Otherwise a `[Retry]` attempt runs live and still records.
- Commit `.e2e/cache/` to share replays with CI and teammates.
  `cache.strict` in CI fails a recording that no longer replays with
  `REPLAY_STALE` (also under an old key; topic `running`); re-record with a
  `read-write` run with `cache.strict` set to false, then commit.

Full reference: docs/features/caching.md, docs/api/E2E/CacheInfo.md.

## Make the agent yours

1. **The goal.** A failed step usually named something the screen does not
   show; reword it with on-screen labels.
2. **`context`.** Vocabulary every step needs (plan names, what a
   "workspace" is), once on `agents.<name>.context`, or per test with
   `[AgentContext]`.
3. **`system`.** How carefully the agent verifies and what it never does.
4. **Tools.** A test API the agent may call mid-flow (seed a cart, mint a
   coupon), as a project tool (below).
5. **The model and its options.** `providerOptions` for reasoning effort
   (wire names, such as `reasoning_effort`), or another model for one
   agent.

## Project tools

A project tool is a function the model can call during a goal, such as a
request to your test API. Build an `AgentTool` and give it to the default agent
in a fixture, keyed by the name the model calls it by:

```csharp
using System.Text.Json.Nodes;
using E2E;
using E2E.NUnit;

public sealed class CheckoutTests : E2ETest
{
    private static readonly HttpClient Http = new();

    protected override IReadOnlyDictionary<string, AgentTool>? AgentTools { get; } =
        new Dictionary<string, AgentTool>
        {
            ["seed_cart"] = new AgentTool(
                description: "Seed the cart with a SKU via the store test API",
                inputSchema: JsonNode.Parse("""
                    { "type": "object", "properties": { "sku": { "type": "string" } }, "required": ["sku"] }
                    """)!.AsObject(),
                mutates: true,
                executeAsync: async (input, token) =>
                    await Http.GetStringAsync($"http://localhost:3000/api/test/cart?sku={Uri.EscapeDataString((string)input["sku"]!)}", token)),
        };

    [Test]
    public async Task Member_checks_out()
    {
        await Agent.ActAsync("seed the cart with SKU {sku}, then check out", new ActOptions
        {
            Params = new Dictionary<string, object?> { ["sku"] = "SHIRT-BLUE-M" },
        });
        await Expect.That(Screen.GetByText("Order confirmed")).ToBeVisibleAsync();
    }
}
```

Outside a fixture, `AgentOptions.Tools` and `E2ESession.AgentTools` take the
same dictionary. A config file cannot declare one as code.

- `mutates: true` marks a tool that changes state. The call takes a slot of
  the step's action budget, and the replay cache cannot replay it: the
  recording stops at the tool (`Cache.Reason` `gap`; under `cache.strict` that
  is not `REPLAY_STALE`), and the recording keeps the tool's name, never its
  arguments. `mutates: false` is the only kind an exploring `AssertAsync`
  offers.
- `platforms: ["ios", "android"]` offers the tool only on those platforms;
  leave it out to offer it everywhere.
- The output is redacted, then bounded to 400 lines and 16 KB; the notice at
  the end says what was left out. Return less, or take a filter.
- A name the agent or harness already uses (`observe`, `complete_step`,
  `navigate`, `back`, `scroll`, `scroll_to`, an action verb, `locate`,
  `run_code`, `test_lines`, `start_recording`, `stop_recording`,
  `report_finding`) is `INVALID_CONFIG`.
- A tool that needs the screen takes the second `AgentTool` constructor,
  whose delegate also gets an `AgentToolContext`: `ObserveAsync` (read-only
  tools only; a mutating tool gets `POLICY_DENIED`), `ReadAsync`, and
  `AttachScreenshotAsync`. A read-only tool can read a node's computed style
  with `context.ReadAsync(new ExecutorTarget(id), new ExecutorReadOptions { Style = ["color"] })`
  (the web engine; allow-listed properties in `ComputedStyles.ComputedStyleProperties`).
- A JSON config declares command tools, which cannot read the screen. Code adds
  tools built with the second constructor: `config.WithTools(tools, agent)` puts
  them beside the declared ones (a tool of the same name replaces it). An MCP
  session serves them with a context that can `ObserveAsync` (the whole screen,
  with the tree and pixels it asks for), `ReadAsync` (a read-only tool, on an
  engine that reads computed styles) and `AttachScreenshotAsync`, which saves
  the PNG under `<output>/results/mcp/<session>/` and returns
  `<session>:artifact:<n>`. A custom platform is set
  the same way: `config.WithTarget(name, engine)` takes the engine's platform,
  and a tool's `platforms` may name it.
- Not ported from upstream: building a tool from an AI SDK tool
  (`defineTool`, `toModelOutput`).

On a device, `MobileTools.Create(engine)` from `E2E.Mobile` builds the tool
pack upstream calls `mobileTools` (`open_app`, `swipe`, `alert`), offered only
on the platforms of the engines you pass; return it from `AgentTools` beside
your own. Prefer the target's `App.BundleId` over `open_app` when every test
starts in the same app, so the step replays with no model call. A tool that
needs a raw driver session gets it from `MobileTools.UnstableDeviceSession(engines)`
(unstable; its calls are not steps and skip redaction, so declare a mutating
tool `mutates: true`).

Decision models: `Executor.DecisionExecutor(new DecisionExecutorOptions { Model = new OpenAIDecisionModel("gpt-6-luna") })`
(`E2E.Decision`) is an `IStepExecutor` that acts through a decision model and a
small text model for field values; set it as `AgentOptions.Executor`. Provider
factories (`TypeSafeAiProvider`, `GatewayDecisionProvider`), `ExperimentalDecide.RunAsync`,
telemetry, and URL file parts are in the decision-models guide. Not ported: the
`--debug` agent step table. To see every model call, use `E2E_AI_TRACE=1`
(topic `debugging`).

Full reference: docs/api/E2E/AgentTool.md, docs/api/E2E/AgentToolContext.md, docs/docs/decision-models.mdx, docs/get-started/mobile.mdx.

## Custom executors

An executor runs the `ActAsync` and `AssertAsync` steps of an agent. Write one
when `System` and project tools are not enough.

| Option | You write | The runtime keeps |
| --- | --- | --- |
| `ToolLoop.CreateToolLoopExecutor` | The tools and the prompt. The loop adds only `complete_step`. | Budgets, loop guards, verdicts, and usage counts |
| `IStepExecutor` | `RunStepAsync(context, token)`. A model is optional. | The step deadline, redacted observations, checked actions, and the verdict |
| `AcpExecutor.ClaudeCode(options)`, `AcpExecutor.Codex(options)`, `AcpExecutor.Create(command, args, options)` (`E2E.Acp`) | Nothing for a preset. | The same as `IStepExecutor`; the agent gets the built-in action tools as an MCP server |

A coding agent the user already signs in to runs agent steps with no model
provider (`AcpExecutor.ClaudeCode(...)`, `AcpExecutor.Codex()`), and answers
`WaitForAsync` and `ExtractAsync` itself (`IStepExecutor.Answers`).

`AcpExecutor.Codex()` also redacts the login Codex saved in `CODEX_HOME/auth.json`
(`codex.api-key`, `codex.id-token`, `codex.access-token`, `codex.refresh-token`) and the key of
an explicit `api-key` `DEFAULT_AUTH_REQUEST` (`codex.api-key`). A key in `CODEX_API_KEY` or
`OPENAI_API_KEY` signs Codex in when it has no login; with `APP_SERVER_LOGS` set the preset
sends no sign-in request, since the adapter would log the key.

The run redacts the provider keys it finds in the environment (`OPENAI_API_KEY`,
`ANTHROPIC_API_KEY`, ...) from whatever an executor returns, as
`<secret:NAME>`. `ProviderKeys` (`E2E`) covers the rest, for an executor that knows
of other keys or that cuts or keeps text before the run sees it:

| Member | Use |
| --- | --- |
| `ProviderKeys.RegisterProviderKey(name, value)` | A key your agent signs in with that no listed variable holds, such as one it reads from its own login file. Shows as `<secret:name>` from then on. `name` takes letters, digits, `_`, `.`, and `-` (`ArgumentException` otherwise); a value shorter than 20 characters, longer than 8,192, or null is left alone. |
| `ProviderKeys.RegisterProviderKeys(env)` | The listed variables of an environment you start an agent with, when it isn't the run's own. |
| `ProviderKeys.RedactSecrets(text)` | Text you cut short or keep before returning it. Redact first: half a key is no longer a match. |
| `ProviderKeys.RedactProviderKeys(text)` | Text the run already redacted, such as an `AnswerAsync` question, right before it leaves: only the provider keys known now. |
| `ProviderKeys.RedactStepText(context, text)` | Text you send your agent that the run did not build, such as a prompt with your own `System`: the step's secrets and the provider keys known now, and no value an earlier test learned. Call it right before the text leaves. |

Set one as `AgentOptions.Executor` for a named agent,
`E2ESessionOptions.AgentExecutor` for the default agent, or override
`AgentExecutor` in the fixture. A config file cannot hold one:
`E2EConfig.WithExecutor(executor, agent)` puts one on a loaded config. The
entry still takes `Model`, `Judge`, `Context`, and the budgets, and refuses
`System` and `Tools` beside an executor (`INVALID_CONFIG`): pass those to the
executor. `WaitForAsync` and `ExtractAsync` use the judge, or the model. With
neither, they reach the executor's optional `AnswerAsync(ExecutorQuestion, token)`
when `Answers` is true: e2e sends the redacted screen and the instruction as text
(`Prompt`, with the response schema in it, after `System`), plus the screenshot in
`Images` (`ExecutorImage`) when the call asks for `Vision`, and validates the JSON
in the returned `ExecutorAnswer.Text`, asking again when it is invalid. Without
`AnswerAsync` they fail with `MODEL_UNAVAILABLE`. A custom executor with no model
fails only those two this way.

`Explore` runs on an executor whose `Extend(ExecutorExtension)` returns a copy that
follows `extension.System` and offers `extension.Tools`;
`AgentTools.CreateProjectTools(context, tools)` runs those tools under the step's
accounting. Without `Extend`, explore runs the built-in agent in the executor's place.

Keep the loop, change the vocabulary. This agent has two tools: one reads the
screen, one taps a node by its id.

```csharp
using System.Text.Json;
using E2E;
using E2E.NUnit;

public sealed class TapOnlyTests : E2ETest
{
    private static JsonElement Schema(string json) => JsonDocument.Parse(json).RootElement;

    protected override IAgentModel? CreateModel() => /* your model */ null;

    protected override IStepExecutor? AgentExecutor => ToolLoop.CreateToolLoopExecutor(new ToolLoopExecutorOptions
    {
        Name = "tap-only",
        System = _ => "Read the screen before acting. Tap controls by their id from the latest read.",
        BuildPrompt = context => Task.FromResult(context.Step.Instruction),
        Tools = (context, _) =>
        [
            new ToolLoopTool(
                new ModelTool { Name = "read_screen", Description = "Read the screen as text, one node per line as #id role \"name\"", Parameters = Schema("""{ "type": "object", "properties": {} }""") },
                async (_, token) => new ToolLoopResult((await context.ObserveAsync(cancellationToken: token)).Text)),
            new ToolLoopTool(
                new ModelTool { Name = "tap", Description = "Tap a node by its id from the latest read_screen", Parameters = Schema("""{ "type": "object", "properties": { "id": { "type": "string" } }, "required": ["id"] }""") },
                async (call, token) =>
                {
                    await context.Actions.TapAsync(new ExecutorTarget(call.Arguments.GetProperty("id").GetString()!.TrimStart('#')), token);
                    return new ToolLoopResult("Tapped.");
                }),
        ],
    });
}
```

- The loop runs at most `MaxModelCalls` turns per step, and offers only
  `complete_step` on the last two turns. A step whose turns run out without a
  `complete_step` call fails with `STEP_NO_CONCLUSION`. A tool that throws is
  a failed call the model reads, except a hard stop of the step
  (`StepExecutors.IsRuntimeHardStop(error)`: end the step and rethrow).
- `context.Actions` checks, counts, and records each action, so the steps
  replay from the cache and run on every engine that supports the verb. A tool
  that works outside it wraps its body in
  `context.Budgets.RunToolAsync(name, mutates, body)`. Do not call
  `context.Actions` or `context.ObserveAsync` inside a mutating body.
- To keep the built-in actions beside your own tools, add
  `AgentTools.CreateGrammarTools(context, new GrammarToolsOptions { Guard = body => helpers.GuardAsync(body) })`
  to the list `Tools` returns, and start `System` with `DefaultAgent.BaseRules`.
  An action names its node by the id alone, as `target` (`drag` also takes `to`).
- An executor that drives a model outside the loop gets the built-in verdict
  from `AgentTools.CreateVerdictTool(context.Step.Kind)`: give the model its
  `Tool` and `AgentTools.VerdictRules`, run each `complete_step` call with
  `Execute(call)`, and return `Verdict` once `Concluded`.
- A blocked verdict needs a code from `StepExecutors.BlockableCodes`.
  `STEP_BUDGET_EXHAUSTED`, `STEP_TIMEOUT`, or `CANCELLED` are for a spent
  budget, a passed deadline, or a cancelled test only: any other use, and an
  empty summary, is `MODEL_OUTPUT_INVALID`.
- `Cache` sets how the executor's acts use the replay cache: `Inherit` (the
  default) replays a recorded step without calling the executor, and when a
  replay stops part way the executor gets `ReplayedPrefix` and must continue
  from the current screen. `ExecutorCache.Off` never replays or records.
- On an agent with an executor, `AssertAsync` goes to it as a step with `Kind`
  `Assert` (an exploring one too). An assertion step may only read: the
  runtime refuses any action but `observe`, `screenshot`, `scroll`, and
  `scroll_to`, and any `mutates: true` tool, with `POLICY_DENIED`. `Vision` is
  refused with `UNSUPPORTED_CAPABILITY` unless the executor sets
  `IStepExecutor.Vision`.
- `RunStepAsync` gets a token that ends on cancellation, at the step deadline,
  and on any other hard stop; a second after the stop the runtime settles the
  step without the executor.
- Show an image in a tool result with `ToolLoopResult.Pixels`. Set
  `ToolLoopExecutorOptions.BuildMessages` instead of `BuildPrompt` to open the
  step with images (exactly one of the two).
- Not ported: the observation's `Revision`.

Full reference: docs/api/E2E/ToolLoop.md, docs/api/E2E/ToolLoopExecutorOptions.md, docs/api/E2E/StepExecutorContext.md, docs/features/acp.mdx.

## In CI

Run the suite, agent steps included, on every pull request, with the
provider's API key from the CI secrets. A committed `.e2e/cache/` lets CI
replay verified acts with no model call (topic `running`).
