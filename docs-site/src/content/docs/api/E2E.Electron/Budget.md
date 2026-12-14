---
title: "Budget"
description: "One operation's budget, as core's CallBudget keeps it, with this engine's failure translation. Port of upstream's Budget in budget.ts."
editUrl: false
prev: false
next: false
sidebar:
  label: "Budget"
  hidden: true
---

<a id="E2E_Electron_Budget"></a>

Namespace: [E2E.Electron](/api/E2E.Electron/)


```csharp
public sealed class Budget : CallBudget, IDisposable
```


One operation's budget, as core's [CallBudget](/api/E2E.Engine/CallBudget/) keeps it, with this engine's failure translation. Port of upstream's
`Budget` in `budget.ts`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [CallBudget](/api/E2E.Engine/CallBudget/)

**Implements:** [IDisposable](https://learn.microsoft.com/dotnet/api/system.idisposable)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/Budget.cs)

## Constructors

<a id="E2E_Electron_Budget__ctor_"></a>
<a id="E2E_Electron_Budget__ctor_E2E_Engine_OperationContext_System_String_System_TimeProvider_"></a>

### Budget(OperationContext, string, TimeProvider?)


```csharp
public Budget(OperationContext operation, string label, TimeProvider? clock = null)
```


One operation's budget, as core's [CallBudget](/api/E2E.Engine/CallBudget/) keeps it, with this engine's failure translation. Port of upstream's
`Budget` in `budget.ts`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `operation` | [OperationContext](/api/E2E.Engine/OperationContext/) |  |
| `label` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `clock` | [TimeProvider](https://learn.microsoft.com/dotnet/api/system.timeprovider) |  |

## Methods

<a id="E2E_Electron_Budget_SendUnlessRefusedAsync_"></a>
<a id="E2E_Electron_Budget_SendUnlessRefusedAsync__1_System_Func_System_Threading_Tasks_Task___0___System_Func___0_System_Boolean__"></a>

### `SendUnlessRefusedAsync<T>(Func<Task<T>>, Func<T, bool>)`


```csharp
public Task<T> SendUnlessRefusedAsync<T>(Func<Task<T>> input, Func<T, bool> refused)
```


Sends one input as `SendAsync&lt;T&gt;` does, but when `refused` says its answer is a
refusal that reached nothing, leaves the budget as it was before, so a later timeout in a retry is not reported as one that
may have committed. Upstream's `sendUnlessRefused`.

**Type parameters**

| Name | Description |
| --- | --- |
| `T` |  |

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `input` | [Func&lt;Task&lt;T&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-1) |  |
| `refused` | [Func&lt;T, bool&gt;](https://learn.microsoft.com/dotnet/api/system.func-2) |  |

**Returns:** [Task&lt;T&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)
