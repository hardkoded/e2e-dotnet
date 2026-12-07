---
title: "ActOptions"
description: "Values passed into one ActAsync goal. Put fresh data in Unique(string)."
editUrl: false
prev: false
next: false
sidebar:
  label: "ActOptions"
  hidden: true
---

<a id="E2E_ActOptions"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public class ActOptions
```


Values passed into one `ActAsync` goal. Put fresh data in [Unique(string)](/api/E2E/Values/#E2E_Values_Unique_System_String_).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Derived:** [CachingActOptions](/api/E2E/CachingActOptions/)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Agent/Agent.cs)

## Properties

<a id="E2E_ActOptions_Agent_"></a>
<a id="E2E_ActOptions_Agent"></a>

### Agent


```csharp
public string? Agent { get; init; }
```


The named agent that runs the step. Defaults to `default`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_ActOptions_MaxModelCalls_"></a>
<a id="E2E_ActOptions_MaxModelCalls"></a>

### MaxModelCalls


```csharp
public int? MaxModelCalls { get; init; }
```


Model-call budget. Defaults to the configured `MaxModelCalls` and can only lower it.

**Value:** [int?](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_ActOptions_MaxSteps_"></a>
<a id="E2E_ActOptions_MaxSteps"></a>

### MaxSteps


```csharp
public int? MaxSteps { get; init; }
```


Action budget. Defaults to the configured `MaxSteps` (25) and can only lower it.

**Value:** [int?](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_ActOptions_OnAction_"></a>
<a id="E2E_ActOptions_OnAction"></a>

### OnAction


```csharp
public ActionHook? OnAction { get; init; }
```


Runs after each action the step completes, once the screen settles, and before the next one. It also runs for the
actions the replay cache replays. Awaited, and its time counts toward [Timeout](#E2E_ActOptions_Timeout). Observe only: drive
nothing from it. A throw fails the step.

**Value:** [ActionHook](/api/E2E/ActionHook/)

<a id="E2E_ActOptions_OnBeforeAction_"></a>
<a id="E2E_ActOptions_OnBeforeAction"></a>

### OnBeforeAction


```csharp
public BeforeActionHook? OnBeforeAction { get; init; }
```


Runs before each action, replayed ones included, and the step waits for it. It does not wait for the screen to settle. Observe
only: drive nothing from it. A throw fails the step before the action runs.

**Value:** [BeforeActionHook](/api/E2E/BeforeActionHook/)

<a id="E2E_ActOptions_Params_"></a>
<a id="E2E_ActOptions_Params"></a>

### Params


```csharp
public IReadOnlyDictionary<string, object?>? Params { get; init; }
```


**Value:** [IReadOnlyDictionary&lt;string, object&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

<a id="E2E_ActOptions_Timeout_"></a>
<a id="E2E_ActOptions_Timeout"></a>

### Timeout


```csharp
public TimeSpan? Timeout { get; init; }
```


**Value:** [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan)

<a id="E2E_ActOptions_Tools_"></a>
<a id="E2E_ActOptions_Tools"></a>

### Tools


```csharp
public IReadOnlyDictionary<string, AgentTool?>? Tools { get; init; }
```


Tools offered for this call only, beside the agent's configured [Tools](/api/E2E/AgentOptions/#E2E_AgentOptions_Tools); a tool here replaces a configured one
of the same name. A null entry offers nothing, as upstream's `undefined` entry, and leaves a configured tool of that name in place. A custom [IStepExecutor](/api/E2E/IStepExecutor/) receives them as [Tools](/api/E2E/ExecutorStep/#E2E_ExecutorStep_Tools)
only when it declares [Tools](/api/E2E/IStepExecutor/#E2E_IStepExecutor_Tools); otherwise the call fails with `UNSUPPORTED_CAPABILITY`.

**Value:** [IReadOnlyDictionary&lt;string, AgentTool&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)
