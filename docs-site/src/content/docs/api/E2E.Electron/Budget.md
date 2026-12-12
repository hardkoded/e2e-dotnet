---
title: "Budget"
description: "One operation's budget: its deadline, the check every input passes, and whether any input went out, which decides how a failure is reported. Port of upstream..."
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
public sealed class Budget
```


One operation's budget: its deadline, the check every input passes, and whether any input went out, which decides how a failure is
reported. Port of upstream's `Budget` in `budget.ts`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/Budget.cs)

## Constructors

<a id="E2E_Electron_Budget__ctor_"></a>
<a id="E2E_Electron_Budget__ctor_E2E_Engine_OperationContext_System_String_System_TimeProvider_"></a>

### Budget(OperationContext, string, TimeProvider?)


```csharp
public Budget(OperationContext operation, string label, TimeProvider? clock = null)
```


Creates the budget of `operation`, named `label` in its errors.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `operation` | [OperationContext](/api/E2E.Engine/OperationContext/) | The operation. Its [Timeout](/api/E2E.Engine/OperationContext/#E2E_Engine_OperationContext_Timeout) is the budget; none means unbounded. |
| `label` | [string](https://learn.microsoft.com/dotnet/api/system.string) | What the operation does, for its errors. |
| `clock` | [TimeProvider](https://learn.microsoft.com/dotnet/api/system.timeprovider) | .NET-only: the clock the deadlines read, so a test can drive it. Default: the system's. |

## Properties

<a id="E2E_Electron_Budget_Clock_"></a>
<a id="E2E_Electron_Budget_Clock"></a>

### Clock


```csharp
public TimeProvider Clock { get; }
```


.NET-only: the clock the deadlines read. Upstream reads `Date.now()`.

**Value:** [TimeProvider](https://learn.microsoft.com/dotnet/api/system.timeprovider)

<a id="E2E_Electron_Budget_Deadline_"></a>
<a id="E2E_Electron_Budget_Deadline"></a>

### Deadline


```csharp
public Deadline Deadline { get; }
```


The operation's end.

**Value:** [Deadline](/api/E2E.Internal/Deadline/)

<a id="E2E_Electron_Budget_Label_"></a>
<a id="E2E_Electron_Budget_Label"></a>

### Label


```csharp
public string Label { get; }
```


What the operation does, for its errors.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_Budget_Operation_"></a>
<a id="E2E_Electron_Budget_Operation"></a>

### Operation


```csharp
public OperationContext Operation { get; }
```


The operation.

**Value:** [OperationContext](/api/E2E.Engine/OperationContext/)

<a id="E2E_Electron_Budget_Waits_"></a>
<a id="E2E_Electron_Budget_Waits"></a>

### Waits


```csharp
public Deadline Waits { get; }
```


The deadline a wait inside the operation gives up at: a little before the operation's own, so the wait reports what it waited for
rather than a bare timeout.

**Value:** [Deadline](/api/E2E.Internal/Deadline/)

## Methods

<a id="E2E_Electron_Budget_Check_"></a>
<a id="E2E_Electron_Budget_Check"></a>

### Check()


```csharp
public void Check()
```


Throws once the operation ended: its caller stopped waiting, and nothing more may reach the app.

<a id="E2E_Electron_Budget_RunAsync_"></a>
<a id="E2E_Electron_Budget_RunAsync_System_Func_System_Threading_Tasks_Task__"></a>

### `RunAsync(Func<Task>)`


```csharp
public Task RunAsync(Func<Task> work)
```


Runs `work` within the budget and the operation's signal, its failures translated into engine errors.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `work` | [Func&lt;Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-1) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_Budget_RunAsync__1_System_Func_System_Threading_Tasks_Task___0___"></a>

### `RunAsync<T>(Func<Task<T>>)`


```csharp
public Task<T> RunAsync<T>(Func<Task<T>> work)
```


Runs `work` within the budget and the operation's signal, its failures translated into engine errors.

**Type parameters**

| Name | Description |
| --- | --- |
| `T` |  |

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `work` | [Func&lt;Task&lt;T&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-1) |  |

**Returns:** [Task&lt;T&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Electron_Budget_SendAsync_"></a>
<a id="E2E_Electron_Budget_SendAsync_System_Func_System_Threading_Tasks_Task__"></a>

### `SendAsync(Func<Task>)`


```csharp
public Task SendAsync(Func<Task> input)
```


Sends one input, through the check. From here on a timeout or a vanished node is `ACTION_MAY_HAVE_COMMITTED`, which the harness
never retries.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `input` | [Func&lt;Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-1) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_Budget_SendAsync__1_System_Func_System_Threading_Tasks_Task___0___"></a>

### `SendAsync<T>(Func<Task<T>>)`


```csharp
public Task<T> SendAsync<T>(Func<Task<T>> input)
```


Sends one input, through the check. From here on a timeout or a vanished node is `ACTION_MAY_HAVE_COMMITTED`, which the harness
never retries.

**Type parameters**

| Name | Description |
| --- | --- |
| `T` |  |

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `input` | [Func&lt;Task&lt;T&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-1) |  |

**Returns:** [Task&lt;T&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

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
