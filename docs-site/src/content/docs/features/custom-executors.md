---
title: Custom executors
description: "Replace the agent loop with an IStepExecutor, a tool loop, or a coding agent over ACP, and keep the runtime budgets, redaction, and verdicts."
---

An executor runs the `ActAsync` and `AssertAsync` steps of an agent. Write one
when `System` and project tools are not enough.

| Option | You write | The runtime keeps |
| --- | --- | --- |
| `ToolLoop.CreateToolLoopExecutor` | The tools and the prompt. The loop adds only `complete_step`. | Budgets, loop guards, verdicts, and usage counts |
| `IStepExecutor` | `RunStepAsync(context, token)`. A model is optional. | The step deadline, redacted observations, checked actions, and the verdict |
| `AcpExecutor.ClaudeCode(options)`, `AcpExecutor.Codex(options)`, `AcpExecutor.Devin(options)`, `AcpExecutor.Antigravity(options)`, `AcpExecutor.Create(command, args, options)` (`E2E.Acp`) | Nothing for a preset. | The same as `IStepExecutor`; the agent gets the built-in action tools as an MCP server |

A coding agent the user already signs in to runs agent steps with no model
provider (`AcpExecutor.ClaudeCode(...)`, `AcpExecutor.Codex()`, `AcpExecutor.Devin(...)`, `AcpExecutor.Antigravity()`), and answers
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
`AnswerAsync` they fail with `MODEL_UNAVAILABLE`. The JSON can be bare or in a code fence tagged `json` or untagged. The tag can also be `jsonc`, and either tag can be in any case, such as `JSON`. Put the tag right after the three backticks, with no space: a reply that opens with ```` ``` json ```` fails the check, and so does a `jsonc` reply with comments. A custom executor with no model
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
- For a [fresh input](/reference/agent/#fresh-inputs), pass its JSON Pointer
  from `context.Step.InputParams` to
  `context.Actions.TypeParamAsync(new ExecutorTarget(id), "/owner/name")`. It
  uses the same `Type` verb as a literal fill and returns
  `TypeParamResult.Filled`, or `TypeParamResult.Keyboard` when the live step
  needed keyboard input. The keyboard fallback, and copying the string into
  `TypeAsync`, both keep the step from replaying.
- `context.Actions` checks, counts, and records each action, so the steps
  replay from the cache and run on every engine that supports the verb. A tool
  that works outside it wraps its body in
  `context.Budgets.RunToolAsync(name, mutates, body)`; the cache records such a
  call as a gap and stops recording there, whatever its `mutates`. Read-only
  tools of the `ActAsync` call (`context.Step.Tools`) offered through
  `AgentTools.CreateProjectTools(context, context.Step.Tools)` replay under the
  same [cached-run rules](/features/project-tools/#cached-runs) as the built-in
  agent, by name: a tool under another name, or one a loop adds itself with
  `ToolLoopExecutorOptions.Tools`, ends the recording as a gap at its first
  call. An agent with a custom executor has no configured `Tools`, so only the
  call's tools can match. Do not call
  `context.Actions` or `context.ObserveAsync` inside a mutating body.
- To keep the built-in actions beside your own tools, add
  `AgentTools.CreateGrammarTools(context, new GrammarToolsOptions { Guard = body => helpers.GuardAsync(body) })`
  to the list `Tools` returns, and start `System` with `DefaultAgent.BaseRules`.
  An action names its node by the id alone, as `target` (`drag` also takes `to`).
- An executor that drives a model outside the loop gets the built-in verdict
  from `AgentTools.CreateVerdictTool(context.Step.Kind, new VerdictToolOptions { RecordChecks = context.RecordChecks })`:
  give the model its `Tool` and `AgentTools.VerdictRules`, run each
  `complete_step` call with `Execute(call)`, and return `Verdict` once
  `Concluded`. `VerdictToolOptions.Checks = true` offers `verify` without the
  session's check recording.
- A passed `ActAsync` verdict can set `StepVerdict.Verify` to `ReplayCheck`
  values that prove the step worked. e2e tests them against the screen before
  it saves the recording, and a step without valid checks isn't cached.
- When `context.RecordChecks` is set, the model can send a check like
  `{ "node": "n42", "check": "exact", "expected": "Order confirmed" }` in
  `complete_step`. The runner resolves the observed node to a durable locator.
  A rejected check returns a reason the model reads and leaves the verdict open
  for correction: it can observe again and correct the checks, but cannot
  repeat the action. Omit `verify` to finish a successful step without
  recording it. An executor returning a `StepVerdict` directly supplies durable
  `ReplayCheck` locators in `Verify`.
- `DecisionExecutor` picks one visible text for this check: a status, alert, or
  log message, a heading, or text of up to 120 characters on an element with a
  test ID (`ExecutorNode.TestId`).
- When `context.VerifyOnly` is true, inspect the current screen and return a
  verdict. Do not repeat actions: the runtime refuses every mutating action.
  This happens after a replay's checks did not confirm its outcome after
  replayed actions (`end-mismatch`), and while a rejected verify proposal is
  being corrected. Only `observe`, `screenshot`, and non-mutating project tools
  are offered. Check `ReplayedPrefix` for what ran.
- `StepExecutors.DefineExecutor(executor)` returns the executor as its own
  type, so a custom executor keeps its members where an `IStepExecutor` is
  expected. `DefaultAgent.CreateBuiltInAgent(new BuiltInAgentOptions { ... })`
  builds the built-in agent, to wrap in a custom executor.
- A blocked verdict needs a code from `StepExecutors.BlockableCodes`.
  `STEP_BUDGET_EXHAUSTED`, `STEP_TIMEOUT`, or `CANCELLED` are for a spent
  budget, a passed deadline, or a cancelled test only: any other use, and an
  empty summary, is `MODEL_OUTPUT_INVALID`.
- `Cache` sets how the executor's acts use the replay cache: `Inherit` (the
  default) replays a recorded step without calling the executor, and when a
  replay stops part way the executor gets `ReplayedPrefix` and must continue
  from the current screen. When a replay's checks did not confirm its outcome
  after actions ran, `VerifyOnly` is true and the executor only inspects and
  judges the current screen. When replay ran read-only tools from
  `context.Step.Tools`, each call's entry in `ReplayedPrefix.ReplayedActions`
  includes the tool's trimmed JSON output when it holds no secret.
  `ExecutorCache.Off` never replays or records. Assertion steps are never
  cached.
- On an agent with an executor, `AssertAsync` goes to it as a step with `Kind`
  `Assert` (an exploring one too). An assertion step may only read: the
  runtime refuses any action but `observe`, `screenshot`, `scroll`, and
  `scroll_to`, and any `mutates: true` tool, with `POLICY_DENIED`. `Vision` is
  refused with `UNSUPPORTED_CAPABILITY` unless the executor sets
  `IStepExecutor.Vision`, `VisionMode.Off` too. It arrives as
  `ExecutorStep.Vision`, which is null when the call set none; `VisionMode.Off`
  turns off an executor's own screenshots for the call. The `Tools` of an `ActAsync` call follow the same
  rule: they arrive as `ExecutorStep.Tools` only when the executor sets
  `IStepExecutor.Tools`. Offer them to your model with
  `AgentTools.CreateProjectTools(context, context.Step.Tools ?? new Dictionary<string, AgentTool>())`,
  which runs them under the step's accounting.
- `RunStepAsync` gets a token that ends on cancellation, at the step deadline,
  and on any other hard stop; a second after the stop the runtime settles the
  step without the executor.
- Show an image in a tool result with `ToolLoopResult.Pixels`. Set
  `ToolLoopExecutorOptions.BuildMessages` instead of `BuildPrompt` to open the
  step with images (exactly one of the two).
- Not ported: the observation's `Revision`.
