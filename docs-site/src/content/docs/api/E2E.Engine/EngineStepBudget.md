---
title: "EngineStepBudget"
description: "A step's budget (upstream's EngineStepBudget, engine/index.ts): the harness's action, assertion, or test timeout, a number of milliseconds, or none when the..."
editUrl: false
prev: false
next: false
sidebar:
  label: "EngineStepBudget"
  hidden: true
---

<a id="E2E_Engine_EngineStepBudget"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public abstract record EngineStepBudget : IEquatable<EngineStepBudget>
```


A step's budget (upstream's `EngineStepBudget`, `engine/index.ts`): the harness's action, assertion, or test timeout, a number of
milliseconds, or none when the step owns its deadline. .NET-only shape: TypeScript writes the union inline.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;EngineStepBudget&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

**Derived:** [EngineStepBudget.FixedBudget](/api/E2E.Engine/EngineStepBudget.FixedBudget/), [EngineStepBudget.HarnessBudget](/api/E2E.Engine/EngineStepBudget.HarnessBudget/)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/EngineExtension.cs)

## Properties

<a id="E2E_Engine_EngineStepBudget_Action_"></a>
<a id="E2E_Engine_EngineStepBudget_Action"></a>

### Action


```csharp
public static EngineStepBudget Action { get; }
```


The harness's action timeout. The default.

**Value:** [EngineStepBudget](./)

<a id="E2E_Engine_EngineStepBudget_Assertion_"></a>
<a id="E2E_Engine_EngineStepBudget_Assertion"></a>

### Assertion


```csharp
public static EngineStepBudget Assertion { get; }
```


The harness's assertion timeout.

**Value:** [EngineStepBudget](./)

<a id="E2E_Engine_EngineStepBudget_Lifecycle_"></a>
<a id="E2E_Engine_EngineStepBudget_Lifecycle"></a>

### Lifecycle


```csharp
public static EngineStepBudget Lifecycle { get; }
```


The lifecycle timeout (`launch({ timeout })` or the config's `timeout`), capped by the test.

**Value:** [EngineStepBudget](./)

<a id="E2E_Engine_EngineStepBudget_Navigation_"></a>
<a id="E2E_Engine_EngineStepBudget_Navigation"></a>

### Navigation


```csharp
public static EngineStepBudget Navigation { get; }
```


The navigation timeout, which is the lifecycle timeout where none is set; capped by the test.

**Value:** [EngineStepBudget](./)

<a id="E2E_Engine_EngineStepBudget_None_"></a>
<a id="E2E_Engine_EngineStepBudget_None"></a>

### None


```csharp
public static EngineStepBudget None { get; }
```


The step owns its deadline (upstream's `false`).

**Value:** [EngineStepBudget](./)

<a id="E2E_Engine_EngineStepBudget_Test_"></a>
<a id="E2E_Engine_EngineStepBudget_Test"></a>

### Test


```csharp
public static EngineStepBudget Test { get; }
```


The test's own timeout, for a step whose arguments ask for time on top of the action (a paced `keyboard.type`).
    'test' is the time left in the test, or the action timeout in a session with no deadline, such as one from `launch()`.

**Value:** [EngineStepBudget](./)

## Methods

<a id="E2E_Engine_EngineStepBudget_Of_"></a>
<a id="E2E_Engine_EngineStepBudget_Of_System_TimeSpan_"></a>

### Of(TimeSpan)


```csharp
public static EngineStepBudget Of(TimeSpan timeout)
```


A number of milliseconds.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `timeout` | [TimeSpan](https://learn.microsoft.com/dotnet/api/system.timespan) |  |

**Returns:** [EngineStepBudget](./)
