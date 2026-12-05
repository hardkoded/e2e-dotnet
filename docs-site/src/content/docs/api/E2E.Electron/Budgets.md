---
title: "Budgets"
description: "The free functions of budget.ts (withBudget, answerWithin). .NET-only holder name: C# has no free functions."
editUrl: false
prev: false
next: false
sidebar:
  label: "Budgets"
  hidden: true
---

<a id="E2E_Electron_Budgets"></a>

Namespace: [E2E.Electron](/api/E2E.Electron/)


```csharp
public static class Budgets
```


The free functions of `budget.ts` (`withBudget`, `answerWithin`). .NET-only holder name: C# has no free functions.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/Budget.cs)

## Methods

<a id="E2E_Electron_Budgets_AnswerWithinAsync_"></a>
<a id="E2E_Electron_Budgets_AnswerWithinAsync__1_System_Threading_Tasks_Task___0__System_TimeSpan_System_TimeProvider_"></a>

### `AnswerWithinAsync<T>(Task<T>, TimeSpan, TimeProvider?)`


```csharp
public static Task<T?> AnswerWithinAsync<T>(Task<T> pending, TimeSpan timeout, TimeProvider? clock = null)
```


A task's answer, or `default` when it fails or takes longer than `timeout`: for a question the caller can do
without. Upstream's `answerWithin`.

**Type parameters**

| Name | Description |
| --- | --- |
| `T` |  |

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `pending` | [Task&lt;T&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1) | The question. |
| `timeout` | [TimeSpan](https://learn.microsoft.com/dotnet/api/system.timespan) | How long it gets, at least 1 ms. |
| `clock` | [TimeProvider](https://learn.microsoft.com/dotnet/api/system.timeprovider) | .NET-only: the clock the timeout reads, so a test can drive it. Default: the system's. |

**Returns:** [Task&lt;T&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Electron_Budgets_WithBudgetAsync_"></a>
<a id="E2E_Electron_Budgets_WithBudgetAsync_E2E_Engine_OperationContext_System_String_System_Func_E2E_Electron_Budget_System_Threading_Tasks_Task__System_TimeProvider_"></a>

### `WithBudgetAsync(OperationContext, string, Func<Budget, Task>, TimeProvider?)`


```csharp
public static Task WithBudgetAsync(OperationContext operation, string label, Func<Budget, Task> work, TimeProvider? clock = null)
```


Runs `work` on a budget of the operation's own. Upstream's `withBudget`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `operation` | [OperationContext](/api/E2E.Engine/OperationContext/) |  |
| `label` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `work` | [Func&lt;Budget, Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-2) |  |
| `clock` | [TimeProvider](https://learn.microsoft.com/dotnet/api/system.timeprovider) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_Budgets_WithBudgetAsync__1_E2E_Engine_OperationContext_System_String_System_Func_E2E_Electron_Budget_System_Threading_Tasks_Task___0___System_TimeProvider_"></a>

### `WithBudgetAsync<T>(OperationContext, string, Func<Budget, Task<T>>, TimeProvider?)`


```csharp
public static Task<T> WithBudgetAsync<T>(OperationContext operation, string label, Func<Budget, Task<T>> work, TimeProvider? clock = null)
```


Runs `work` on a budget of the operation's own. Upstream's `withBudget`.

**Type parameters**

| Name | Description |
| --- | --- |
| `T` |  |

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `operation` | [OperationContext](/api/E2E.Engine/OperationContext/) |  |
| `label` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `work` | [Func&lt;Budget, Task&lt;T&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-2) |  |
| `clock` | [TimeProvider](https://learn.microsoft.com/dotnet/api/system.timeprovider) |  |

**Returns:** [Task&lt;T&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)
