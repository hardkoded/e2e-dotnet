---
title: Project tools
description: "Give the agent a function it can call during a goal, such as a request to your test API, with AgentTool, mutates, platforms, and mobile tool packs."
---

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

To offer a tool to a single step, pass it in `ActOptions.Tools` of that
`ActAsync` call (`IReadOnlyDictionary<string, AgentTool?>`):

```csharp
await Agent.ActAsync("seed the cart with SKU {sku}, then check out", new ActOptions
{
    Params = new Dictionary<string, object?> { ["sku"] = "SHIRT-BLUE-M" },
    Tools = new Dictionary<string, AgentTool?> { ["seed_cart"] = SeedCart },
});
```

The agent gets these tools beside the configured ones for that call only. A
tool here replaces a configured tool of the same name, and a `null` entry
offers nothing (a configured tool of that name stays). A custom executor takes them only when it declares
`IStepExecutor.Tools` (they arrive as `ExecutorStep.Tools`); otherwise the call
fails with `UNSUPPORTED_CAPABILITY`. A reserved name, or `__proto__`, is
`INVALID_ARGUMENT`.

A value the agent types after a tool returned it, or failed with it, is
not [replayed](/features/caching/): that part of the step runs live on every
run (`Cache.Derived` `tool-output`). Pass a value that stays the same between
runs in `Params` instead.

Outside a fixture, `AgentOptions.Tools` and `E2ESession.AgentTools` take the
same dictionary. A config file cannot declare one as code.

- `mutates: true` marks a tool that changes state. The call takes a slot of
  the step's action budget, and the replay cache cannot replay it: the
  recording stops at the tool (`Cache.Reason` `gap`; under `cache.strict` that
  is `REPLAY_MISSING`, not `REPLAY_STALE`), and the recording keeps the tool's name, never its
  arguments. `mutates: false` is the only kind an exploring `AssertAsync`
  offers.
- `platforms: ["ios", "android"]` offers the tool only on those platforms;
  leave it out to offer it everywhere.
- The output is redacted, then bounded to 400 lines and 16 KB; the notice at
  the end says what was left out. Return less, or take a filter. A tool with a
  `toModelOutput` decides what the model reads of a structured result, and its
  rendering is not cut.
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
  `AttachScreenshotAsync(pixels, label)` adds the image to the step's artifacts
  and returns its artifact id. A reused label gets a numbered file
  (`evidence-2.png`) and never overwrites the earlier image.
- A JSON config declares command tools, which cannot read the screen. Code adds
  tools built with the second constructor: `config.WithTools(tools, agent)` puts
  them beside the declared ones (a tool of the same name replaces it). An MCP
  session serves them with a context that can `ObserveAsync` (the whole screen,
  with the tree and pixels it asks for), `ReadAsync` (a read-only tool, on an
  engine that reads computed styles) and `AttachScreenshotAsync`, which saves
  the PNG under `<output>/results/mcp/<session>/` and returns
  `<session>:artifact:<n>`. A custom platform is set
  the same way: `config.WithTarget(name, handle)` takes the engine handle's platform,
  and a tool's `platforms` may name it.
- A tool can answer a structured value. The third `AgentTool` constructor
  takes a delegate that returns a `JsonNode?`, and an optional `toModelOutput`
  that renders the call's input and the redacted result for the model. Without
  it the model reads the result's compact JSON, and a result over 16 KB is
  that JSON cut at 16 KB. `AgentToolModelOutput.Text`, `.Json` and `.Content`
  are the renderings; `IsError` on a text or JSON output counts as a failed
  call, and over MCP it is an error result (`isError`). The strings and numbers
  of the result, and an object key with a digit in it, are never replayed
  (`Cache.Derived` `tool-output`), and so is the text the tool renders.
  Building a tool from an AI SDK tool (`defineTool`) has no counterpart.
- A tool can call a service. Give `AgentOptions.ToolFactories`
  (or `config.WithToolFactories(factories, agent)`, upstream's `({ services }) => defineTool(...)`
  entry of `tools`) an `AgentToolFactory`: a delegate that receives the config's `ServiceValues`
  and returns the `AgentTool` synchronously. The tool's own delegate awaits the service. The runner
  may call a factory more than once (once per services object), so start nothing and keep no state
  in it. A factory that throws, or returns no tool, is `INVALID_CONFIG`, and a factory name follows
  the same name rules as a tool. Every configured agent's factories are called with the started
  services before any app command starts (in a run, in `E2EHost.OpenAsync`, and in an MCP
  session), so a factory that throws starts no app command and releases its hold on the services
  it started (they stop only when no other holder remains);
  a run with no test to run, and test discovery, call none. A tool passed to one `ActAsync` call replaces a configured one of
  its name, a factory tool included, and `CreateAgent` takes no factories, since a program starts
  no services. A step that calls a tool built by a factory replays from the cache only up to that
  call, even with `mutates: false`, so the tool runs live and reads fresh data; under strict cache
  that call fails the step with `REPLAY_MISSING`, as any gap does. Return only what the step
  needs, since service data reaches the model as plain text.

On a device, `MobileTools.Create(engine)` from `E2E.Mobile` builds the tool
pack upstream calls `mobileTools` (`open_app`, `alert`; a swipe between two points is the agent's built-in `swipe_at`), offered only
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
(see Debugging a run).

## Keep secrets out of a definition

The agent reads `<secret:name>` in place of a secret value in a tool's description and in the `description`, `title` and `$comment` texts of its input schema. The rest of the definition (the name, field names, allowed values) is sent as written, so do not put a secret there. Under the ACP executor only the tool's own description is masked. A schema nested more than 512 levels deep fails the step with `POLICY_DENIED`.
