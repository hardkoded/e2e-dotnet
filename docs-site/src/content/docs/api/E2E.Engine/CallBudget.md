---
title: "CallBudget"
description: "One engine call's budget: its deadline, the check every input passes, and whether any input went out, which decides how a failure is reported. Upstream's Cal..."
editUrl: false
prev: false
next: false
sidebar:
  label: "CallBudget"
  hidden: true
---

<a id="E2E_Engine_CallBudget"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public class CallBudget : IDisposable
```


One engine call's budget: its deadline, the check every input passes, and whether any input went out, which decides how a failure is
reported. Upstream's `CallBudget` (`engine/timing.ts`); the engines' budgets derive from it with their own failure translation.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IDisposable](https://learn.microsoft.com/dotnet/api/system.idisposable)

**Derived:** [Budget](/api/E2E.Electron/Budget/)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/Timing.cs)

## Constructors

<a id="E2E_Engine_CallBudget__ctor_"></a>
<a id="E2E_Engine_CallBudget__ctor_E2E_Engine_OperationContext_System_String_E2E_Engine_CallFailureTranslation_System_TimeProvider_"></a>

### CallBudget(OperationContext, string, CallFailureTranslation?, TimeProvider?)


```csharp
public CallBudget(OperationContext call, string label, CallFailureTranslation? translate = null, TimeProvider? clock = null)
```


Creates the budget of `call`, named `label` in its errors.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `call` | [OperationContext](/api/E2E.Engine/OperationContext/) | The call. Its [Timeout](/api/E2E.Engine/OperationContext/#E2E_Engine_OperationContext_Timeout) is the budget; none means unbounded. |
| `label` | [string](https://learn.microsoft.com/dotnet/api/system.string) | What the call does, for its errors. |
| `translate` | [CallFailureTranslation](/api/E2E.Engine/CallFailureTranslation/) | How a failure is reported. Default: `TranslateCallFailure`. |
| `clock` | [TimeProvider](https://learn.microsoft.com/dotnet/api/system.timeprovider) | .NET-only: the clock the deadlines read, so a test can drive it. Default: the system's. |

## Properties

<a id="E2E_Engine_CallBudget_Call_"></a>
<a id="E2E_Engine_CallBudget_Call"></a>

### Call


```csharp
public OperationContext Call { get; }
```


The call.

**Value:** [OperationContext](/api/E2E.Engine/OperationContext/)

<a id="E2E_Engine_CallBudget_Clock_"></a>
<a id="E2E_Engine_CallBudget_Clock"></a>

### Clock


```csharp
public TimeProvider Clock { get; }
```


.NET-only: the clock the deadlines read. Upstream reads `Date.now()`.

**Value:** [TimeProvider](https://learn.microsoft.com/dotnet/api/system.timeprovider)

<a id="E2E_Engine_CallBudget_Deadline_"></a>
<a id="E2E_Engine_CallBudget_Deadline"></a>

### Deadline


```csharp
public Deadline Deadline { get; }
```


The call's end.

**Value:** [Deadline](/api/E2E.Internal/Deadline/)

<a id="E2E_Engine_CallBudget_Label_"></a>
<a id="E2E_Engine_CallBudget_Label"></a>

### Label


```csharp
public string Label { get; }
```


What the call does, for its errors.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_CallBudget_Sent_"></a>
<a id="E2E_Engine_CallBudget_Sent"></a>

### Sent


```csharp
public bool Sent { get; }
```


Whether input went out. Upstream's `sent`.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Engine_CallBudget_Waits_"></a>
<a id="E2E_Engine_CallBudget_Waits"></a>

### Waits


```csharp
public Deadline Waits { get; }
```


The deadline a wait inside the call gives up at (`WaitDeadline`).

**Value:** [Deadline](/api/E2E.Internal/Deadline/)

## Methods

<a id="E2E_Engine_CallBudget_Check_"></a>
<a id="E2E_Engine_CallBudget_Check"></a>

### Check()


```csharp
public void Check()
```


Throws once the call ended: its caller stopped waiting, and nothing more may reach the app. Upstream's `check`.

<a id="E2E_Engine_CallBudget_Dispose_"></a>
<a id="E2E_Engine_CallBudget_Dispose"></a>

### Dispose()


```csharp
public void Dispose()
```


Stops watching the call's signal.

<a id="E2E_Engine_CallBudget_Live_"></a>
<a id="E2E_Engine_CallBudget_Live"></a>

### Live()


```csharp
public bool Live()
```


Whether the call still runs: not cancelled, and neither its timer nor its deadline says it ended. Upstream's `live`.

**Returns:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Engine_CallBudget_RunAsync_"></a>
<a id="E2E_Engine_CallBudget_RunAsync_System_Func_System_Threading_Tasks_Task__"></a>

### `RunAsync(Func<Task>)`


```csharp
public Task RunAsync(Func<Task> work)
```


Runs `work` within the budget and the call's signal, its failures translated into engine errors. A call that already
ended never runs it. A call that times out while a wait inside it is in a later read reports what the wait last saw. Upstream's `run`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `work` | [Func&lt;Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-1) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Engine_CallBudget_RunAsync__1_System_Func_System_Threading_Tasks_Task___0___"></a>

### `RunAsync<T>(Func<Task<T>>)`


```csharp
public Task<T> RunAsync<T>(Func<Task<T>> work)
```


Runs `work` within the budget and the call's signal, its failures translated into engine errors. A call that already
ended never runs it. A call that times out while a wait inside it is in a later read reports what the wait last saw. Upstream's `run`.

**Type parameters**

| Name | Description |
| --- | --- |
| `T` |  |

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `work` | [Func&lt;Task&lt;T&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-1) |  |

**Returns:** [Task&lt;T&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Engine_CallBudget_SendAsync_"></a>
<a id="E2E_Engine_CallBudget_SendAsync_System_Func_System_Threading_Tasks_Task__"></a>

### `SendAsync(Func<Task>)`


```csharp
public Task SendAsync(Func<Task> input)
```


Sends one input, through the check. From here on a timeout or a vanished node is `ACTION_MAY_HAVE_COMMITTED`, which the harness
never retries. Upstream's `send`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `input` | [Func&lt;Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-1) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Engine_CallBudget_SendAsync__1_System_Func_System_Threading_Tasks_Task___0___"></a>

### `SendAsync<T>(Func<Task<T>>)`


```csharp
public virtual Task<T> SendAsync<T>(Func<Task<T>> input)
```


Sends one input, through the check. From here on a timeout or a vanished node is `ACTION_MAY_HAVE_COMMITTED`, which the harness
never retries. Upstream's `send`.

**Type parameters**

| Name | Description |
| --- | --- |
| `T` |  |

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `input` | [Func&lt;Task&lt;T&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-1) |  |

**Returns:** [Task&lt;T&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Engine_CallBudget_Withdraw_"></a>
<a id="E2E_Engine_CallBudget_Withdraw"></a>

### Withdraw()


```csharp
public Action Withdraw()
```


Takes back what `SendAsync<T>` marked, for an input that reached nothing after all (a refusal, or a call still
held before it goes out), and returns what marks it sent again. It clears the mark whatever was sent before, so only the caller knows the
input is the call's first: it must not withdraw a later one, or an earlier input that went out reads as unsent. Upstream's `withdraw`.

**Returns:** [Action](https://learn.microsoft.com/dotnet/api/system.action)
