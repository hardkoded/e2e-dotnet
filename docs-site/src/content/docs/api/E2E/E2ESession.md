---
title: "E2ESession"
description: "One test attempt: an engine session, the fixtures, and the replay cache. Call Complete after the test body. Disposing without Complete records the attempt as..."
editUrl: false
prev: false
next: false
sidebar:
  label: "E2ESession"
  hidden: true
---

<a id="E2E_E2ESession"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed class E2ESession : IAsyncDisposable
```


One test attempt: an engine session, the fixtures, and the replay cache.
Call `Complete` after the test body. Disposing without
`Complete` records the attempt as failed.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IAsyncDisposable](https://learn.microsoft.com/dotnet/api/system.iasyncdisposable)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Run/E2ESession.cs)

## Properties

<a id="E2E_E2ESession_Agent_"></a>
<a id="E2E_E2ESession_Agent"></a>

### Agent


```csharp
public Agent Agent { get; }
```


**Value:** [Agent](/api/E2E/Agent/)

<a id="E2E_E2ESession_App_"></a>
<a id="E2E_E2ESession_App"></a>

### App


```csharp
public App App { get; }
```


**Value:** [App](/api/E2E/App/)

<a id="E2E_E2ESession_Context_"></a>
<a id="E2E_E2ESession_Context"></a>

### Context


```csharp
public TestContext Context { get; }
```


**Value:** [TestContext](/api/E2E/TestContext/)

<a id="E2E_E2ESession_HandedOff_"></a>
<a id="E2E_E2ESession_HandedOff"></a>

### HandedOff


```csharp
public int HandedOff { get; }
```


**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_E2ESession_InputTokens_"></a>
<a id="E2E_E2ESession_InputTokens"></a>

### InputTokens


```csharp
public int InputTokens { get; }
```


**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_E2ESession_Missed_"></a>
<a id="E2E_E2ESession_Missed"></a>

### Missed


```csharp
public int Missed { get; }
```


**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_E2ESession_ModelCalls_"></a>
<a id="E2E_E2ESession_ModelCalls"></a>

### ModelCalls


```csharp
public int ModelCalls { get; }
```


**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_E2ESession_OutputTokens_"></a>
<a id="E2E_E2ESession_OutputTokens"></a>

### OutputTokens


```csharp
public int OutputTokens { get; }
```


**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_E2ESession_Replayed_"></a>
<a id="E2E_E2ESession_Replayed"></a>

### Replayed


```csharp
public int Replayed { get; }
```


**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_E2ESession_Request_"></a>
<a id="E2E_E2ESession_Request"></a>

### Request


```csharp
public APIRequest Request { get; }
```


The `request` fixture of this attempt, the same as `Context.Request` (upstream's `request` fixture).

**Value:** [APIRequest](/api/E2E/APIRequest/)

<a id="E2E_E2ESession_Screen_"></a>
<a id="E2E_E2ESession_Screen"></a>

### Screen


```csharp
public Screen Screen { get; }
```


**Value:** [Screen](/api/E2E/Screen/)

## Methods

<a id="E2E_E2ESession_CaptureFailureEvidenceAsync_"></a>
<a id="E2E_E2ESession_CaptureFailureEvidenceAsync_System_Exception_"></a>

### CaptureFailureEvidenceAsync(Exception)


```csharp
public Task CaptureFailureEvidenceAsync(Exception error)
```


Looks at the app once more and keeps what the screen holds, the moment a failure is known: an adapter calls it when
the test body fails, ahead of the test's own teardown, so a teardown that navigates away cannot replace the evidence
(upstream's `captureEvidence`). It looks once per attempt. A failure that first lands in the teardown is
looked at when the session is released. Only an attempt whose trace page is kept looks.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `error` | [Exception](https://learn.microsoft.com/dotnet/api/system.exception) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_E2ESession_CloseSoftFailures_"></a>
<a id="E2E_E2ESession_CloseSoftFailures"></a>

### CloseSoftFailures()


```csharp
public TestException? CloseSoftFailures()
```


Ends `expect.soft` collection and returns one `ASSERTION_FAILED`
for every failure kept since the session started, or null. Call it when
the test body settles and fail the test with the result. Later soft
matchers throw as hard ones would.

**Returns:** [TestException](/api/E2E/TestException/)

<a id="E2E_E2ESession_Complete_"></a>
<a id="E2E_E2ESession_Complete_System_Exception_System_Threading_CancellationToken_"></a>

### Complete(Exception?, CancellationToken)


```csharp
public void Complete(Exception? error = null, CancellationToken cancellationToken = default)
```


Writes verified acts and evicts the unverified ones this attempt recorded or
replayed. A passed or skipped attempt confirms only what a later check verified.
An act that missed the cache and never passed leaves its key alone. An entry a
verified replay finished, or one that already holds the same flow, is not
rewritten. A model outage leaves existing entries in place, unless a failure on the app implicated them too. A cancelled
`cancellationToken` writes nothing.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `error` | [Exception](https://learn.microsoft.com/dotnet/api/system.exception) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

<a id="E2E_E2ESession_DisposeAsync_"></a>
<a id="E2E_E2ESession_DisposeAsync"></a>

### DisposeAsync()


```csharp
public ValueTask DisposeAsync()
```


Performs application-defined tasks associated with freeing, releasing, or
resetting unmanaged resources asynchronously.

**Returns:** [ValueTask](https://learn.microsoft.com/dotnet/api/system.threading.tasks.valuetask) — A task that represents the asynchronous dispose operation.

<a id="E2E_E2ESession_LaunchAsync_"></a>
<a id="E2E_E2ESession_LaunchAsync_E2E_TestLaunchOptions_"></a>

### LaunchAsync(TestLaunchOptions)


```csharp
public Task<Context> LaunchAsync(TestLaunchOptions options)
```


The `launch` fixture: opens another client of the test's target, or of another configured one, on a fresh handle of its engine. Its
steps are in the test's record under its name, its video is among the test's artifacts, and it closes with the test or through its own
[CloseAsync()](/api/E2E/Context/#E2E_Context_CloseAsync). With [Session](/api/E2E/TestLaunchOptions/#E2E_TestLaunchOptions_Session) it starts from a saved session the test lists
([E2ESessionsAttribute](/api/E2E/E2ESessionsAttribute/)); with [Storage](/api/E2E/TestLaunchOptions/#E2E_TestLaunchOptions_Storage) from those bytes. Rejects with
`UNSUPPORTED_CAPABILITY` outside a running test, or on an engine that hosts one context. Upstream's `launch()`
(`createLaunch`, `run/test-launch.ts`).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [TestLaunchOptions](/api/E2E/TestLaunchOptions/) | The context's name, and what it starts from. |

**Returns:** [Task&lt;Context&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_E2ESession_SettleAttemptAsync_"></a>
<a id="E2E_E2ESession_SettleAttemptAsync_System_Threading_CancellationToken_"></a>

### SettleAttemptAsync(CancellationToken)


```csharp
public Task SettleAttemptAsync(CancellationToken cancellationToken = default)
```


Collects a failure the engine holds from a path no step awaited (a route or dialog handler), within the cleanup budget, and
throws it as it was so its code is kept. An adapter calls it when the test body has settled, then again after the teardown, before
the verdict. Upstream's `settleAttempt`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)
