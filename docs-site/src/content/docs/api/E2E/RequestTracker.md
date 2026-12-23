---
title: "RequestTracker"
description: "A live request log returned by context.TrackRequestsAsync. Disposing it (await using) stops tracking. Upstream's RequestTracker and createRequestTracker (web..."
editUrl: false
prev: false
next: false
sidebar:
  label: "RequestTracker"
  hidden: true
---

<a id="E2E_RequestTracker"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed class RequestTracker : IAsyncDisposable
```


A live request log returned by `context.TrackRequestsAsync`. Disposing it (`await using`) stops tracking. Upstream's
`RequestTracker` and `createRequestTracker` (`web/src/request-tracker.ts`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IAsyncDisposable](https://learn.microsoft.com/dotnet/api/system.iasyncdisposable)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Run/RequestTracker.cs)

## Properties

<a id="E2E_RequestTracker_Count_"></a>
<a id="E2E_RequestTracker_Count"></a>

### Count


```csharp
public int Count { get; }
```


Number of matching requests seen so far; keeps counting past the 2,000 entries [Requests()](#E2E_RequestTracker_Requests) retains.

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

## Methods

<a id="E2E_RequestTracker_At_"></a>
<a id="E2E_RequestTracker_At_System_Int32_"></a>

### At(int)


```csharp
public TrackedRequest? At(int index)
```


Matching request at 0-based `index` (negative indices count from the end), or `null`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `index` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |

**Returns:** [TrackedRequest](/api/E2E/TrackedRequest/)

<a id="E2E_RequestTracker_Clear_"></a>
<a id="E2E_RequestTracker_Clear"></a>

### Clear()


```csharp
public void Clear()
```


Clears recorded requests and resets the wait cursor without stopping tracking.

<a id="E2E_RequestTracker_DisposeAsync_"></a>
<a id="E2E_RequestTracker_DisposeAsync"></a>

### DisposeAsync()


```csharp
public ValueTask DisposeAsync()
```


Stops tracking, as [StopAsync()](#E2E_RequestTracker_StopAsync) does.

**Returns:** [ValueTask](https://learn.microsoft.com/dotnet/api/system.threading.tasks.valuetask)

<a id="E2E_RequestTracker_First_"></a>
<a id="E2E_RequestTracker_First"></a>

### First()


```csharp
public TrackedRequest? First()
```


First recorded matching request, or `null` if none yet.

**Returns:** [TrackedRequest](/api/E2E/TrackedRequest/)

<a id="E2E_RequestTracker_Last_"></a>
<a id="E2E_RequestTracker_Last"></a>

### Last()


```csharp
public TrackedRequest? Last()
```


Most recent recorded matching request, or `null` if none yet.

**Returns:** [TrackedRequest](/api/E2E/TrackedRequest/)

<a id="E2E_RequestTracker_Requests_"></a>
<a id="E2E_RequestTracker_Requests"></a>

### Requests()


```csharp
public IReadOnlyList<TrackedRequest> Requests()
```


Snapshot of all recorded matching requests, in request-start order.

**Returns:** [IReadOnlyList&lt;TrackedRequest&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_RequestTracker_StopAsync_"></a>
<a id="E2E_RequestTracker_StopAsync"></a>

### StopAsync()


```csharp
public Task StopAsync()
```


Stops recording new requests. Recorded requests stay readable. Calling it again does nothing more.

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_RequestTracker_WaitForAsync_"></a>
<a id="E2E_RequestTracker_WaitForAsync_E2E_TrackedRequestWaitOptions_System_Threading_CancellationToken_"></a>

### WaitForAsync(TrackedRequestWaitOptions?, CancellationToken)


```csharp
public Task<TrackedRequest> WaitForAsync(TrackedRequestWaitOptions? options = null, CancellationToken cancellationToken = default)
```


Waits for the next unconsumed matching request. It is cursor-based: it sees requests recorded before the call, and each call
takes a later one. With the default [Settled](/api/E2E/TrackedRequestStage/#E2E_TrackedRequestStage_Settled) stage a still pending request is passed over
until it settles, so successive waits need not return requests in the order they started.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [TrackedRequestWaitOptions](/api/E2E/TrackedRequestWaitOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;TrackedRequest&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_RequestTracker_WaitForAsync_System_Func_E2E_TrackedRequest_System_Boolean__E2E_TrackedRequestWaitOptions_System_Threading_CancellationToken_"></a>

### `WaitForAsync(Func<TrackedRequest, bool>, TrackedRequestWaitOptions?, CancellationToken)`


```csharp
public Task<TrackedRequest> WaitForAsync(Func<TrackedRequest, bool> predicate, TrackedRequestWaitOptions? options = null, CancellationToken cancellationToken = default)
```


Waits for the next unconsumed matching request `predicate` accepts.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `predicate` | [Func&lt;TrackedRequest, bool&gt;](https://learn.microsoft.com/dotnet/api/system.func-2) |  |
| `options` | [TrackedRequestWaitOptions](/api/E2E/TrackedRequestWaitOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;TrackedRequest&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_RequestTracker_WaitForAsync_System_Func_E2E_TrackedRequest_System_Threading_Tasks_Task_System_Boolean___E2E_TrackedRequestWaitOptions_System_Threading_CancellationToken_"></a>

### `WaitForAsync(Func<TrackedRequest, Task<bool>>, TrackedRequestWaitOptions?, CancellationToken)`


```csharp
public Task<TrackedRequest> WaitForAsync(Func<TrackedRequest, Task<bool>> predicate, TrackedRequestWaitOptions? options = null, CancellationToken cancellationToken = default)
```


Waits for the next unconsumed matching request `predicate` accepts.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `predicate` | [Func&lt;TrackedRequest, Task&lt;bool&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-2) |  |
| `options` | [TrackedRequestWaitOptions](/api/E2E/TrackedRequestWaitOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;TrackedRequest&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)
