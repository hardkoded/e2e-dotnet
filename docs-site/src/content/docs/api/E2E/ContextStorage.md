---
title: "ContextStorage"
description: "A context's persisted storage, as one opaque Blob a context of the same engine and app restores. Upstream's ContextStorage (types/context.ts), carried by eve..."
editUrl: false
prev: false
next: false
sidebar:
  label: "ContextStorage"
  hidden: true
---

<a id="E2E_ContextStorage"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed class ContextStorage
```


A context's persisted storage, as one opaque [Blob](/api/E2E.Engine/Blob/) a context of the same engine and app restores.
Upstream's `ContextStorage` (`types/context.ts`), carried by every context.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Run/ContextStorage.cs)

## Methods

<a id="E2E_ContextStorage_ClearAsync_"></a>
<a id="E2E_ContextStorage_ClearAsync_System_Threading_CancellationToken_"></a>

### ClearAsync(CancellationToken)


```csharp
public Task ClearAsync(CancellationToken cancellationToken = default)
```


Clears the storage and leaves the app closed. Call `App.OpenAsync()` to start again.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_ContextStorage_GetAsync_"></a>
<a id="E2E_ContextStorage_GetAsync_System_Threading_CancellationToken_"></a>

### GetAsync(CancellationToken)


```csharp
public Task<Blob> GetAsync(CancellationToken cancellationToken = default)
```


Reads the storage: cookies and local storage on a browser. The Blob holds credentials in plaintext: keep it out
of logs and version control. Fails with `UNSUPPORTED_CAPABILITY` on an engine with no storage capability.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;Blob&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_ContextStorage_SetAsync_"></a>
<a id="E2E_ContextStorage_SetAsync_E2E_Engine_Blob_System_Threading_CancellationToken_"></a>

### SetAsync(Blob, CancellationToken)


```csharp
public Task SetAsync(Blob storage, CancellationToken cancellationToken = default)
```


Replaces the whole storage with a Blob [GetAsync(CancellationToken)](#E2E_ContextStorage_GetAsync_System_Threading_CancellationToken_) returned, refusing one read on another engine,
engine version, or app (`SESSION_MISMATCH`) or past its expiry (`SESSION_EXPIRED`). Leaves the app closed:
call `App.OpenAsync()` to load it.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `storage` | [Blob](/api/E2E.Engine/Blob/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)
