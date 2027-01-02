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
  The built-in agent can replay recorded `ActAsync` steps without a model: the
  first call that needs a model fails with `MODEL_UNAVAILABLE` (exit 2)
  when none is configured, and the message names the call (`agent.act requires
  a model`). With caching off, the check runs when the agent is selected.
  A hosted model whose key variable is unset fails each model call with
  `MODEL_UNAVAILABLE` (the message names the variable, no request is sent, and
  only the steps that call the model fail); a rejected key is
  `MODEL_PROVIDER_FAILED`.
- A dense screen is cut to `maxObservationBytes` and `maxInputTokens`; the step's
  instruction and `Params` count against `maxInputTokens` and leave it less room, and
  `maxContextBytes` caps `context` (topic: docs/features/agent-budgets.md).
- `tools` declares command tools (docs/reference/agent.mdx, "Command tools");
  tools as code are `AgentTools` (see "Project tools").
- In code, `ModelProviders` and `Subscriptions` build the same clients, and a
  fixture can override `CreateModel()` and `CreateJudge()`.

A custom `IAgentModel` reads `ModelMessage.Images`, answers a judgment as
structured output, honors `ModelRequest.ToolChoice`, and reports `Usage`
(docs/reference/agent.mdx, "Custom models").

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

An engine failure inside an agent step (an `AssertAsync`, `WaitForAsync`, or `ExtractAsync` look, or an action) also throws an `AgentException`, with the engine's error as `InnerException`: a stale node is `LOCATOR_NOT_FOUND`, a node that cannot take the action is `ACTION_FAILED`, and an unsupported capability is `POLICY_DENIED`.

`ActOptions`:

- `Params`: values the instruction names as `{placeholders}`. The runner fills
  a `Secret`, at any depth. Use `Values.Unique(...)` for a fresh value the
  agent enters into a field, and plain values for choices and targets. The
  agent fills it with `type_param` by its JSON Pointer, and the replay fills
  that field with the current value. It cannot contain `{{param:`. Only simple
  forms record: fills, fixed selections, and one final button tap, with the
  form, options, and button named in the instruction or plain params. Other
  steps call the model (`Cache.NotRecorded` `param-collision`, reason in the detail)
  and fail under `cache.strict`. A custom executor passes a pointer from
  `context.Step.InputParams` to `context.Actions.TypeParamAsync`.
- `Timeout`: 30 s by default (`StepTimeout` on the fixture). An agent call's
  `Timeout` above 2147483647 ms is `INVALID_ARGUMENT`.
- `MaxSteps` and `MaxModelCalls` (default 25 each) may only lower the agent's
  limits, else `INVALID_ARGUMENT`.
- `Agent`: the named agent that runs the step.
- `Tools`: project tools (`AgentTool`, by name) offered to this call only,
  beside the agent's own; one here replaces a configured tool of the same
  name, and a `null` entry offers nothing. A custom executor takes them only
  when it sets `IStepExecutor.Tools` (they arrive as `ExecutorStep.Tools`),
  else `UNSUPPORTED_CAPABILITY`. A cached run runs a read-only tool
  (`mutates: false`, no `toModelOutput`, no `needsApproval`) again and goes on only when it returns
  what it did before; a mutating tool, or a tool an executor brings itself,
  ends the recording as a gap. An ACP agent's call is checked against the
  tool's `InputSchema` before the tool runs; a call that fails it answers
  `invalid input: <path>: <message>` (secrets masked) and never runs the tool.
- `OnAction` and `OnBeforeAction`: observe each action, replayed ones
  included; never drive the app (docs/reference/agent.mdx, "ActAsync hooks").
- No `Schema` (use `ExtractAsync`) and no `Vision`: the model decides when it
  needs pixels.

Name the target as the screen names it; the agent picks the verb from its
tools, and a step that needs a verb its engine lacks is
`AUTOMATION_UNSUPPORTED`: do that part with `Screen` actions instead. Verbs,
`upload`, `press`, `check`, tabs, and the commit rule: docs/reference/agent.mdx,
"Action tools".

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
- An instruction that is null, empty, or only whitespace is
  `INVALID_ARGUMENT` before any model call, for `AssertAsync`, `WaitForAsync`
  and `ExtractAsync`.
- `Vision`: `VisionMode.Off` (default) is the text snapshot, `On` adds a
  screenshot, `Only` sends the screenshot alone (docs/reference/agent.mdx,
  "Vision and agreement"). On a custom executor, `Off` set on an `AssertAsync` call differs
  from leaving `Vision` out: it turns the executor's pixels off for that call,
  and needs `IStepExecutor.Vision`.
- `WaitForAsync` judges when the screen or its location changes, up to
  `Timeout` (default `judgmentTimeout`, 30 s), then `STEP_TIMEOUT`. It needs a
  model (or a custom executor that answers it itself, `IStepExecutor.Answers`), is never cached, and spends judgments
  every run; raise `Interval` (default 3 s) for a screen that keeps changing.
  It waits for content that loads after the step, which `AssertAsync` (one
  look) does not.
- `ExtractAsync<T>`: the type is the schema; the answer must deserialize into
  `T`. Data the screen does not show is `ASSERTION_INCONCLUSIVE`, never `""`
  or `0`; to accept absence, make the member nullable and ask for it
  (`"the phone, or null when none is shown"`). A `[Description]` on a member
  or the type is the schema's `description`, which the model reads; secret
  values in it are masked.
- `AssertAsync` keeps a screenshot under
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

Full reference: docs/features/assertions.md.

## Write instructions the model can execute

- Give each test one behavior and one goal. An `ActAsync` instruction can
  give several steps toward that goal. Name the fields, options, and
  buttons the test depends on. Specify the order when it matters. Use the
  words on screen: `"open the Billing tab"`, not `"upgrade"`.
- Keep arrange actions on the starting state, and split a long flow only at a
  meaningful screen transition (docs/reference/agent.mdx, "Splitting a flow").

- Put test data in `Params` and use placeholders, never pasted values.
- Leave routine waiting, scrolling, and retries to the runner.
- End the test with a check of the outcome the test guarantees, such as a
  single payment. Each passing `ActAsync` records its own replay checks; a
  passing locator or engine matcher, `AssertAsync`, or wait after it keeps the
  recordings of the `ActAsync` calls that finished before the check started
  when a later step fails, across all clients in the test (await concurrent
  actions before the final check). Close an arrange block of `ActAsync` goals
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
`Secret`'s value; a password field's value is left out, and a secure field's line reads
`value=<secure>` with the `[secure]` state. A line lists a node's `testid`,
a link's `href`, and the `placeholder` of a field with no name. An `href` on
the app's origin shows as its path, any other as the whole URL reduced to
origin and path (`?…`, `#…`, `data:…` for what was dropped), so a token in a
link's query or fragment never reaches the model (one in the path of an
app-origin link does, unless it is a registered secret); `GetAttributeAsync("href")` still reads the
whole value. The text selected in the focused field is listed as
`selection="..."` when the engine reports one; a secure field or a field
holding a registered secret has none. Nothing the model returns runs as code
or selectors: the runner validates every tool call first.

Pixels reach `act` through `screenshot` and the point tools (`tap_at`,
`hover_at`, `drag_at`, `swipe_at`, `type_at`, `press_at`, `select_at`), and a
judgment gets pixels only with `Vision`. `swipe_at` moves a finger between two
points on an engine with the `swipeTo` pointer kind and no `dragTo` one, such
as a device. It records and replays like `drag_at`: the start is placed inside
the node under it and the path is kept from there, so a replay needs no model
call. `OnAction` reports it as a `SwipeAtActionEvent` with `From` and `To`. The
device tool pack (`MobileTools.Create`) has `open_app` and `alert`, and no swipe tool; `TvTools` adds `tv_remote` and
`FoldTools` adds `fold`. The loop guards against stuck steps: a goal that
repeats one action ("add seven items") passes while each call gets a new
result, up to 12 in a row (docs/reference/agent.mdx, "Pixels and loop guards").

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

A passing `ActAsync` records its actions and up to six replay checks
(`ReplayCheck`: `TestId`, `Role`, `Name`, `Text`, `WithinTestId`,
`WithinLabel`, `BeforeLabel`, `Check`, `Expected`) that prove the step
worked. Every check must pass, at least one must be new since the step
reached the final screen, and no unexpected alert may have appeared; a step
whose checks are missing, invalid, or don't prove its last action isn't
recorded. The next run replays the actions and runs the checks with no model
call, and the agent continues from the current screen when the app no
longer matches. `AssertAsync` can reuse recorded checks when the whole
observation matches; a cache miss calls the judge even under `cache.strict`.
`WaitForAsync` and `ExtractAsync` always call the model.

- On by default (`read-write`), `read-only` in CI, off with
  `"cache": { "mode": "off" }` (or `E2E_NO_CACHE=1`); the config's `cache`
  may also be the bare mode string (`"cache": "read-write"`). Entries are
  `*.replay.yaml` files in `.e2e/cache/`; deleting the directory only slows the
  next run. Commit only `*.replay.yaml`. `verify` and `steps` can be edited by
  hand: an edited recording replays but is never overwritten or evicted, so
  delete it to record again. An invalid hand-edited recording names the field
  that broke it and, for a check, the rule it broke, such as
  `invalid verify[0].expected: must be a quoted string` or `invalid summary`, in
  `e2e cache ls`, the step's cache detail, and the `REPLAY_STALE` error, without
  printing the value.
  JSON recordings of earlier releases do not replay. A cache of
  your own is an `IStepCache` set with `E2EConfig.WithCacheStore(store)`.
  `Launch.LaunchAsync` takes the same defaults: the launch `Cache` may be a
  bare `CacheMode`, and a `CacheConfig` whose `Mode` is unset is read-write,
  or read-only in CI, while an explicit mode is honored as written.
- When recording, the model is asked to read the result of its last action
  before calling `complete_step`, and to write `verify` from that result. A
  verdict sent in the same turn as its last action can pass the step but cannot
  supply replay checks.
- The recording is saved when the test passes, or, if the test fails later,
  when a later passing locator expectation or engine matcher, `AssertAsync`,
  `WaitForAsync`, or `locator.WaitForAsync` started after the step finished.
  A plain-value `Assert.That`, `Expect.Poll`, `ExtractAsync`, another
  `ActAsync`, or a read confirms nothing for a later failure. When an
  `Expect.Soft` assertion fails, later checks do not confirm steps that were
  still unchecked; steps that run after it can still be saved. If the engine
  couldn't confirm an action took effect, the step is left uncached.
- A replay check can use `pattern` for a changing number inside a label
  (`Order #{integer}`, `Download {positive} Mbps`; the number may have thousands
  separators, such as `1,012`), `exact` for a result
  message, `withinTestId` for a count, and pair a disappearance or zero count
  with a positive result. On replay an alert seen during recording can appear
  again before the same action; a new or changed alert stops replay. Replay
  waits for an alert the last action answered to fade. After the
  last action the destination and checks share `expect.timeout` (`5 s` by
  default). Outside `cache.strict`, replay reserves half the remaining step
  time (up to `20 s`) for the agent.
- When a replay's checks do not hold after replayed actions (`end-mismatch`),
  the executor runs in verify-only mode: it only observes and screenshots and
  judges whether the step took effect, without acting again. A step whose
  result was already showing before replay began is a miss, and the agent runs
  it from the start. Changing an earlier `ActAsync` invalidates later recordings in
  the same attempt (the key chains the previous act's key).
- `e2e cache clear` exits 2 when it could not delete a file: it clears the
  rest and names what it left.
- Only the first attempt replays, except under `cache.strict`. Commit
  `.e2e/cache/` to share replays with CI. Under `cache.strict`, `ActAsync`
  never calls a model: a recording whose checks hold replays, and one that no
  longer replays (its checks fail, its key changed, or it is invalid or
  unreadable) fails with `REPLAY_STALE`, and a step with no complete recording
  (none, a `gap` or `truncated` one, or an incomplete accessibility tree)
  fails with `REPLAY_MISSING` (rewrite that step; recording it again changes
  nothing). A `REPLAY_MISSING` with reason `no-entry` adds: If a read-write run
  saved nothing, check its cache detail for an incomplete accessibility tree
  or missing checks. A `REPLAY_MISSING`
  at a recorded read-only project tool is different: replay ran the tool again
  and it threw, returned other data, or returned output that can't be cached.
  If it threw because its service was briefly down, rerun once the service is
  back; if its output changed for good, run once in `read-write` mode without
  `cache.strict` and commit the updated entry.
  `AssertAsync`, `WaitForAsync`, and `ExtractAsync` still call theirs.
  Details: docs/reference/agent.mdx, "Replay keys and misses".
- A cached tap, hover, or drag at a point recorded inside a control waits
  until the point lands inside that control on screen, and a drag that
  waits for one end stops if a control named like the other end appears
  meanwhile, or leaves while the recorded point has to pick between them.
  Once replay matches a control by test ID, it keeps that ID while waiting
  or retrying the action; a same-named replacement without that ID can't
  take its place. Retries also check the control's observed role, name,
  placeholder, and input purpose, including details absent from the
  recording. If the control had a test ID and same-named controls were on
  screen, the retry needs that test ID too. A drag with an ambiguous drop
  point stops even while a source already on screen is still loading
  (hidden, without a box, or out of view); a source not on screen yet
  still waits.
- A control with a stable test id is recorded with its label as
  `actionLabel`: the id finds it, the label only vetoes it. A renamed id or
  label stops the replay. So does a control whose row, dialog, or named
  section now reads differently (`within`, `withinTestId`). In a recording
  you can write `actionLabelPattern` (`Checkout ({integer})`) in place of
  `actionLabel`, or `alertText` for the message a system dialog must show.
  For later actions, `RecordedAction.OnPath` records where the agent saw the
  control and replay waits for that location before acting.
- Custom executors see `StepExecutorContext.RecordChecks` when the step can be
  recorded, return `ReplayCheck` values in `StepVerdict.Verify`, and get
  `StepExecutorContext.VerifyOnly` when they may only inspect the screen
  (docs/features/custom-executors.md). The ACP and decision executors do both;
  `DecisionExecutor` records one visible text, from a status, alert, log,
  heading, or a node with a test ID (`ExecutorNode.TestId`).

Full reference: docs/features/caching.md, docs/reference/config.mdx ("Replay cache").

## Make the agent yours

1. **The goal.** A failed step usually named something the screen does not
   show; reword it with on-screen labels.
2. **`context`.** Vocabulary every step needs (plan names, what a
   "workspace" is), once on `agents.<name>.context`, or per test with
   `[AgentContext]`.
3. **`system`.** How carefully the agent verifies and what it never does.
4. **Tools.** A test API the agent may call mid-flow (seed a cart, mint a
   coupon), as a project tool (below), on the agent or for one step:
   `ActAsync(goal, new ActOptions { Tools = ... })`. To call a configured
   service, give `ToolFactories` an `AgentToolFactory`
   (`services => new AgentTool(...)`); every agent's factories are called with
   the started services before any session opens, so a throwing factory
   opens none and releases its hold on the services (they stop
   only when no other holder remains), and a step that calls one replays
   from the cache only up to that call. Keep secret values out of a tool's definition:
   only its description and the `description`, `title` and `$comment` texts of
   its input schema are masked.
5. **The model and its options.** `providerOptions` for reasoning effort
   (wire names, such as `reasoning_effort`), or another model for one
   agent.

## Project tools

A project tool is a function the model can call during a goal, such as a
request to your test API. Build an `AgentTool` and return it from the fixture's
`AgentTools`, keyed by the name the model calls it by. `mutates: true` marks a
tool that changes state: it takes a slot of the action budget and the replay
cache cannot replay it. A read-only tool (`mutates: false`) can call
`ObserveAsync(new ExecutorObserveOptions { Tree = true })` for the redacted
screen. For exact CSS values, use `context.EvaluateAsync<T>(...)` in a web
test. Outside a fixture, `AgentOptions.Tools` takes
the same dictionary. A tool with an
`AgentToolContext` can keep a screenshot as evidence with
`AttachScreenshotAsync(pixels, label)`. It writes `<label>.png` into the
attempt's artifact directory and returns the artifact id; a reused label gets a
numbered file (`evidence-2.png`) and never overwrites the earlier image. A tool
can answer a `JsonNode?`: the model reads its JSON (cut at 16 KB) unless the
tool's `toModelOutput` (`AgentToolModelOutput`) renders it from the call's input
and the result. The first inline image of a `Content` output goes to the model beside its text (any other media shows as a placeholder). Values in the result are never replayed from the cache.

Full reference: docs/features/project-tools.md.

## Custom executors

An executor runs the `ActAsync` and `AssertAsync` steps of an agent. Write one
when `System` and project tools are not enough: `ToolLoop.CreateToolLoopExecutor`,
an `IStepExecutor`, or `AcpExecutor.ClaudeCode(...)`, `AcpExecutor.Codex()`,
`AcpExecutor.Devin(new NativeAcpOptions { Model = "swe" })`, or `AcpExecutor.Antigravity()` to run
steps through a coding agent the user already signs in to. Install and sign in to the agent first. For another
coding agent, pass its stdio ACP command to `AcpExecutor.Create(command, args, options)`. Set it as
`AgentOptions.Executor`, or override `AgentExecutor` in the fixture.

Full reference: docs/features/custom-executors.md, docs/features/acp.mdx.

## In CI

Run the suite, agent steps included, on every pull request, with the
provider's API key from the CI secrets. A committed `.e2e/cache/` lets CI
replay passing acts whose replay checks hold, with no model call (topic
`running`).

You can omit the key if every `ActAsync` and `AssertAsync` replays from the
committed cache and all checks use locators. A missing or stale recording that
falls back to calling the model, `WaitForAsync`, and an `AssertAsync` without a
matching recording need an explicit `model`. Without one, the call fails with
`MODEL_UNAVAILABLE`. With `E2E_NO_CACHE=1` (or `"cache": { "mode": "off" }`),
the built-in agent checks for a model before the first step.
