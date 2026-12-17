---
title: "PendingErrors"
description: "The failures a handle reported as error events, on their way to the step they fail. One reported while a step run through StepAsync<T> that verifies (an asse..."
editUrl: false
prev: false
next: false
sidebar:
  label: "PendingErrors"
  hidden: true
---

<a id="E2E_Engine_PendingErrors"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed class PendingErrors
```


The failures a handle reported as `error` events, on their way to the step they fail. One reported while a step run through
`StepAsync<T>` that verifies (an assertion, `waitForURL`) is running aborts that step's call, so its wait ends at once and it fails
with the reported error, even when its read matched, provided `run` observes the token it is handed. Core's own assertions and
`waitForURL` check around the call instead (`PendingFirstAsync`): a report during a blocked read does not end that read at once. Any other waits for the next step that enters the handle, or for the settle: an action that opened a dialog
(`evaluate('confirm()')`) still answers what the dialog's dismissal gave it. Upstream's `PendingErrors`
(`engine/pending-errors.ts`). Safe for concurrent use: an engine reports from its own threads. `StepAsync<T>` serves the steps an
engine's `Extend` builds, which the session wraps through `PendingFirst` and `EngineResults.WithScreenSteps`; the session's own calls use [ThrowFirst()](#E2E_Engine_PendingErrors_ThrowFirst) and
`ThrowOver`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/PendingErrors.cs)

## Fields

<a id="E2E_Engine_PendingErrors_MaxUnsettled"></a>

### MaxUnsettled


```csharp
public const int MaxUnsettled = 16
```


Failures held for a step or the settle, at most; past it the rest are dropped, so a handler that throws on every event cannot grow the
queue without bound. One handed to a running step is always held. Upstream's `MAX_UNSETTLED`.

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

## Properties

<a id="E2E_Engine_PendingErrors_Waiting_"></a>
<a id="E2E_Engine_PendingErrors_Waiting"></a>

### Waiting


```csharp
public bool Waiting { get; }
```


Whether a failure waits that no step threw yet, held ones included.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

## Methods

<a id="E2E_Engine_PendingErrors_Drain_"></a>
<a id="E2E_Engine_PendingErrors_Drain"></a>

### Drain()


```csharp
public Exception? Drain()
```


Empties the queue for the settle, held failures included; the first, if any, is what went wrong and the rest its cascade. Upstream's
`drain`.

**Returns:** [Exception](https://learn.microsoft.com/dotnet/api/system.exception)

<a id="E2E_Engine_PendingErrors_Report_"></a>
<a id="E2E_Engine_PendingErrors_Report_System_Exception_"></a>

### Report(Exception)


```csharp
public void Report(Exception error)
```


Takes one failure the handle reported. The oldest running step that verifies, and was not given up on, is handed it and its call's token
cancelled (the wait ends at once only if the step's `run` observes that token);
with no such step it waits for the next step or the settle.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `error` | [Exception](https://learn.microsoft.com/dotnet/api/system.exception) |  |

<a id="E2E_Engine_PendingErrors_StepAsync_"></a>
<a id="E2E_Engine_PendingErrors_StepAsync__1_E2E_Engine_EngineCall_System_Func_E2E_Engine_EngineCall_System_Threading_Tasks_Task___0___System_Boolean_"></a>

### `StepAsync<TResult>(EngineCall, Func<EngineCall, Task<TResult>>, bool)`


```csharp
public Task<TResult> StepAsync<TResult>(EngineCall call, Func<EngineCall, Task<TResult>> run, bool verifies)
```


The form of `StepAsync<T>` an engine's own steps take: over the [EngineCall](/api/E2E.Engine/EngineCall/) each hears (upstream's `step` of `PendingErrors` over `call`).

**Type parameters**

| Name | Description |
| --- | --- |
| `TResult` |  |

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `call` | [EngineCall](/api/E2E.Engine/EngineCall/) |  |
| `run` | [Func&lt;EngineCall, Task&lt;TResult&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-2) |  |
| `verifies` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) |  |

**Returns:** [Task&lt;TResult&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Engine_PendingErrors_StepAsync__1_E2E_Engine_OperationContext_System_Func_E2E_Engine_OperationContext_System_Threading_Tasks_Task___0___System_Boolean_"></a>

### `StepAsync<TResult>(OperationContext, Func<OperationContext, Task<TResult>>, bool)`


```csharp
public Task<TResult> StepAsync<TResult>(OperationContext call, Func<OperationContext, Task<TResult>> run, bool verifies)
```


Runs one engine step. A pending failure is thrown before `run` starts, and in place of its own failure
(`ThrowOver`). In a step that `verifies`, one reported while it runs aborts the call `run`
was handed and is thrown in place of whatever `run` ends with, success included, so a wait ends once `run` observes that token (a `run` that ignores it keeps being awaited) and a read that
matched while the app failed does not pass. Over `ACTION_MAY_HAVE_COMMITTED` it stays queued instead. Upstream's `step`.

**Type parameters**

| Name | Description |
| --- | --- |
| `TResult` |  |

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `call` | [OperationContext](/api/E2E.Engine/OperationContext/) |  |
| `run` | [Func&lt;OperationContext, Task&lt;TResult&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-2) |  |
| `verifies` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) |  |

**Returns:** [Task&lt;TResult&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Engine_PendingErrors_ThrowFirst_"></a>
<a id="E2E_Engine_PendingErrors_ThrowFirst"></a>

### ThrowFirst()


```csharp
public void ThrowFirst()
```


Throws the oldest failure no step threw yet, if any, save one a running step holds.

<a id="E2E_Engine_PendingErrors_ThrowOver_"></a>
<a id="E2E_Engine_PendingErrors_ThrowOver_System_Exception_System_Threading_CancellationToken_"></a>

### ThrowOver(Exception, CancellationToken)


```csharp
public void ThrowOver(Exception cause, CancellationToken signal)
```


Throws a pending failure in place of the `cause` a step's call failed with: one reported while the call ran is its cause,
as a route handler that failed aborts the request the call waited on. Not when the step was given up on (`signal`
cancelled), where nothing would read it, nor over `ACTION_MAY_HAVE_COMMITTED`, which must stay what tells the caller input may have
reached the app. Either way it stays queued. Upstream's `throwOver`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cause` | [Exception](https://learn.microsoft.com/dotnet/api/system.exception) |  |
| `signal` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |
