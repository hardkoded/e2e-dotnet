---
title: "AgentTools"
description: "The built-in agent's tool vocabulary (upstream's agent/primitives.ts). CreateGrammarTools and CreateVerdictTool are public, for a tool loop or an executor th..."
editUrl: false
prev: false
next: false
sidebar:
  label: "AgentTools"
  hidden: true
---

<a id="E2E_AgentTools"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public static class AgentTools
```


The built-in agent's tool vocabulary (upstream's `agent/primitives.ts`). `CreateGrammarTools` and
`CreateVerdictTool` are public, for a tool loop or an executor that keeps the built-in actions and verdicts.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Agent/AgentTools.cs)

## Fields

<a id="E2E_AgentTools_VerdictRules"></a>

### VerdictRules


```csharp
public const string VerdictRules = "Finish with complete_step when the step's goal is achieved, or you are certain it cannot be. Conclude from the newest screen and changes already in this conversation; never guess success. Observe again before concluding only when the newest result shows work still in progress (a spinner, \"Saving…\", a pending state), or when a press that commits something (a save, a submit, a delete) showed no confirmation. complete_step status is passed, failed, or blocked. blocked means credentials, the environment, or test setup prevented a verdict, and requires an errorCode."
```


Upstream's `VERDICT_RULES`: the guidance for [VerdictTool](/api/E2E/VerdictTool/). The tool loop appends it to the instructions of every
executor it builds, so an executor outside the loop gives it to its own model beside the tool.
The tool is `complete_step`, and it takes an `errorCode`, as upstream's.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

## Methods

<a id="E2E_AgentTools_CreateGrammarTools_"></a>
<a id="E2E_AgentTools_CreateGrammarTools_E2E_StepExecutorContext_E2E_GrammarToolsOptions_"></a>

### CreateGrammarTools(StepExecutorContext, GrammarToolsOptions?)


```csharp
public static IReadOnlyList<ToolLoopTool> CreateGrammarTools(StepExecutorContext context, GrammarToolsOptions? options = null)
```


Upstream's `createGrammarTools`: the built-in agent's action tools for the verbs the step's engine supports, each answering what
changed on screen. Offer them from [Tools](/api/E2E/ToolLoopExecutorOptions/#E2E_ToolLoopExecutorOptions_Tools) beside tools of your own, and begin the executor's
[System](/api/E2E/ToolLoopExecutorOptions/#E2E_ToolLoopExecutorOptions_System) with [BaseRules](/api/E2E/DefaultAgent/#E2E_DefaultAgent_BaseRules). Every call runs through the step's own actions, so it is
authorized, counted, recorded, and replayed from the cache. The context must be one the runtime opened for a step, as the built-in
agent's is. The screen presenter and the failure causes stay internal, as upstream's do.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `context` | [StepExecutorContext](/api/E2E/StepExecutorContext/) |  |
| `options` | [GrammarToolsOptions](/api/E2E/GrammarToolsOptions/) |  |

**Returns:** [IReadOnlyList&lt;ToolLoopTool&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_AgentTools_CreateProjectTools_"></a>
<a id="E2E_AgentTools_CreateProjectTools_E2E_StepExecutorContext_System_Collections_Generic_IReadOnlyDictionary_System_String_E2E_AgentTool__"></a>

### `CreateProjectTools(StepExecutorContext, IReadOnlyDictionary<string, AgentTool>)`


```csharp
public static IReadOnlyList<ToolLoopTool> CreateProjectTools(StepExecutorContext context, IReadOnlyDictionary<string, AgentTool> tools)
```


Upstream's `createProjectTools`: runs the tools from [AgentTool](/api/E2E/AgentTool/) under a step's accounting, for an executor that offers
them. A tool is offered only on the platforms it declares, and an assertion is offered the tools that read the app and none that change
it. A mutating tool takes an action slot, and failures propagate to the caller. The context must be one the runtime opened for a step.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `context` | [StepExecutorContext](/api/E2E/StepExecutorContext/) |  |
| `tools` | [IReadOnlyDictionary&lt;string, AgentTool&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2) |  |

**Returns:** [IReadOnlyList&lt;ToolLoopTool&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_AgentTools_CreateVerdictTool_"></a>
<a id="E2E_AgentTools_CreateVerdictTool_System_Nullable_E2E_ExecutorStepKind__E2E_VerdictToolOptions_"></a>

### CreateVerdictTool(ExecutorStepKind?, VerdictToolOptions?)


```csharp
public static VerdictTool CreateVerdictTool(ExecutorStepKind? kind = null, VerdictToolOptions? options = null)
```


Upstream's `createVerdictTool`: the `complete_step` tool with the closed blocked-code policy, and the verdict it collected. Make a
fresh one for each step: the first accepted verdict is final.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `kind` | `ExecutorStepKind?` | The step's kind. On [Act](/api/E2E/ExecutorStepKind/#E2E_ExecutorStepKind_Act), `ASSERTION_INCONCLUSIVE` is dropped from a failed verdict the same way, since only an assertion can be inconclusive. Omit it to keep every code a failed verdict sends. |
| `options` | [VerdictToolOptions](/api/E2E/VerdictToolOptions/) | Upstream's `VerdictToolOptions`: whether the tool offers `verify`. |

**Returns:** [VerdictTool](/api/E2E/VerdictTool/)
