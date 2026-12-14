---
title: "Timing"
description: "Cancellation with the engine error taxonomy (upstream engine/timing.ts)."
editUrl: false
prev: false
next: false
sidebar:
  label: "Timing"
  hidden: true
---

<a id="E2E_Engine_Timing"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public static class Timing
```


Cancellation with the engine error taxonomy (upstream `engine/timing.ts`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/Timing.cs)

## Methods

<a id="E2E_Engine_Timing_CallAborted_"></a>
<a id="E2E_Engine_Timing_CallAborted_System_Threading_CancellationToken_System_Threading_CancellationToken_System_String_"></a>

### CallAborted(CancellationToken, CancellationToken, string)


```csharp
public static EngineException CallAborted(CancellationToken signal, CancellationToken timeoutSignal, string label)
```


What a call whose signal aborted fails with: `OPERATION_TIMEOUT` when its budget ran out (`timeoutSignal` is
cancelled, as upstream's abort reason is a timeout reason), so an engine can still report `ACTION_MAY_HAVE_COMMITTED`, and
`CANCELLED` otherwise. Upstream's `callAborted`; `timeoutSignal` is [TimeoutSignal](/api/E2E.Engine/OperationContext/#E2E_Engine_OperationContext_TimeoutSignal),
which stands for the abort reason a [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) lacks.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `signal` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) | The call's signal. Upstream's `signal`. |
| `timeoutSignal` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) | The token that cancels when the call's budget ran out. Default: never. |
| `label` | [string](https://learn.microsoft.com/dotnet/api/system.string) | What the call does, for the error. |

**Returns:** [EngineException](/api/E2E/EngineException/)

<a id="E2E_Engine_Timing_RaceAbortAsync_"></a>
<a id="E2E_Engine_Timing_RaceAbortAsync_System_Func_System_Threading_Tasks_Task__System_Threading_CancellationToken_System_String_System_Threading_CancellationToken_"></a>

### `RaceAbortAsync(Func<Task>, CancellationToken, string, CancellationToken)`


```csharp
public static Task RaceAbortAsync(Func<Task> work, CancellationToken cancellationToken, string label, CancellationToken timeoutSignal = default)
```


Checks cancellation before dispatching the work, then abandons the wait on abort. The work an abort abandons keeps running,
and its late failure is absorbed so it never surfaces as an unobserved exception. An abort whose budget ran out
(`timeoutSignal` is cancelled, as upstream's abort reason is a timeout reason) rejects as `OPERATION_TIMEOUT`;
any other abort rejects as `CANCELLED`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `work` | [Func&lt;Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-1) | The work to dispatch. |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) | The signal that abandons the wait. Upstream's `signal`. |
| `label` | [string](https://learn.microsoft.com/dotnet/api/system.string) | What the call does, for the error. |
| `timeoutSignal` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) | The token that cancels when the call's budget ran out. Default: never. |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Engine_Timing_RaceAbortAsync__1_System_Func_System_Threading_Tasks_Task___0___System_Threading_CancellationToken_System_String_System_Threading_CancellationToken_"></a>

### `RaceAbortAsync<T>(Func<Task<T>>, CancellationToken, string, CancellationToken)`


```csharp
public static Task<T> RaceAbortAsync<T>(Func<Task<T>> work, CancellationToken cancellationToken, string label, CancellationToken timeoutSignal = default)
```


Checks cancellation before dispatching the work, then abandons the wait on abort. The work an abort abandons keeps running,
and its late failure is absorbed so it never surfaces as an unobserved exception. An abort whose budget ran out
(`timeoutSignal` is cancelled, as upstream's abort reason is a timeout reason) rejects as `OPERATION_TIMEOUT`;
any other abort rejects as `CANCELLED`.

**Type parameters**

| Name | Description |
| --- | --- |
| `T` |  |

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `work` | [Func&lt;Task&lt;T&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-1) | The work to dispatch. |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) | The signal that abandons the wait. Upstream's `signal`. |
| `label` | [string](https://learn.microsoft.com/dotnet/api/system.string) | What the call does, for the error. |
| `timeoutSignal` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) | The token that cancels when the call's budget ran out. Default: never. |

**Returns:** [Task&lt;T&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Engine_Timing_TranslateCallFailure_"></a>
<a id="E2E_Engine_Timing_TranslateCallFailure_System_Exception_System_String_System_Boolean_"></a>

### TranslateCallFailure(Exception, string, bool)


```csharp
public static Exception TranslateCallFailure(Exception cause, string label, bool committed)
```


The default [CallFailureTranslation](/api/E2E.Engine/CallFailureTranslation/): a classified error stays as it is, except that a timeout, a cancellation, or a
retryable failure after input went out is `ACTION_MAY_HAVE_COMMITTED`, which the harness never retries. Anything else is
`ENGINE_FAILURE`, or `ACTION_MAY_HAVE_COMMITTED` once input went out. Upstream's `translateCallFailure`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cause` | [Exception](https://learn.microsoft.com/dotnet/api/system.exception) |  |
| `label` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `committed` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) |  |

**Returns:** [Exception](https://learn.microsoft.com/dotnet/api/system.exception)

<a id="E2E_Engine_Timing_WaitDeadline_"></a>
<a id="E2E_Engine_Timing_WaitDeadline_System_TimeSpan_System_TimeProvider_"></a>

### WaitDeadline(TimeSpan, TimeProvider?)


```csharp
public static Deadline WaitDeadline(TimeSpan timeout, TimeProvider? clock = null)
```


The deadline a wait inside a call of `timeout` gives up at: a little before the call's own, so it reports what it
waited for rather than a bare timeout. Upstream's `waitDeadline`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `timeout` | [TimeSpan](https://learn.microsoft.com/dotnet/api/system.timespan) | The call's budget. |
| `clock` | [TimeProvider](https://learn.microsoft.com/dotnet/api/system.timeprovider) | .NET-only: the clock the deadline reads, so a test can drive it. Default: the system's. |

**Returns:** [Deadline](/api/E2E.Internal/Deadline/)
