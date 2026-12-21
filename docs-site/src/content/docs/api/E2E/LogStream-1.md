---
title: "LogStream<T>"
description: "What an attempt kept of the app's console or its errors, oldest first (upstream's LogStream). It keeps 500 errors, 500 console errors and warnings, and 500 o..."
editUrl: false
prev: false
next: false
sidebar:
  label: "LogStream<T>"
  hidden: true
---

<a id="E2E_LogStream_1"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed class LogStream<T>
```


What an attempt kept of the app's console or its errors, oldest first (upstream's `LogStream`). It keeps 500 errors, 500 console
errors and warnings, and 500 other console entries, each dropping its oldest past the cap, so chatter never pushes an error out. Each
test, retry, and context starts with none.

**Type parameters**

| Name | Description |
| --- | --- |
| `T` | A [LogEntry](/api/E2E/LogEntry/) or an [AppError](/api/E2E/AppError/). |

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Core/LogStream.cs)

## Methods

<a id="E2E_LogStream_1_SnapshotAsync_"></a>
<a id="E2E_LogStream_1_SnapshotAsync_System_Threading_CancellationToken_"></a>

### SnapshotAsync(CancellationToken)


```csharp
public Task<IReadOnlyList<T>> SnapshotAsync(CancellationToken cancellationToken = default)
```


Every entry this view holds now, as a new list. Runs as the step `app.logs.snapshot` or `app.errors.snapshot`, or the screen's
`screen.logs.snapshot` or `screen.errors.snapshot`. Throws `UNSUPPORTED_CAPABILITY` when the engine does not declare it.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) | Cancels the read. |

**Returns:** [Task&lt;IReadOnlyList&lt;T&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_LogStream_1_Subscribe_"></a>
<a id="E2E_LogStream_1_Subscribe_System_Action__0__System_Threading_CancellationToken_"></a>

### `Subscribe(Action<T>, CancellationToken)`


```csharp
public IDisposable Subscribe(Action<T> listener, CancellationToken cancellationToken = default)
```


Calls `listener` with each entry this view holds, oldest first, then with each one that arrives, until the returned
[IDisposable](https://learn.microsoft.com/dotnet/api/system.idisposable) is disposed, `cancellationToken` is canceled, or the attempt ends (upstream's
`subscribe(listener, { signal })`). The existing entries arrive just after `Subscribe` returns, so the listener can dispose
what it returned from its first entry. Every listener receives entries in the order the stream holds them, even when a listener logs.
Call `Watch().Subscribe(...)` to receive only new entries. A listener runs inside the engine's notification, so what it throws
is ignored: a failing listener neither blocks later entries nor fails the attempt. Throws `UNSUPPORTED_CAPABILITY` when the
engine does not declare it.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `listener` | [Action&lt;T&gt;](https://learn.microsoft.com/dotnet/api/system.action-1) | Called with each entry, one at a time, after the secrets of the attempt are redacted from it. |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) | Upstream's `signal`: stops the subscription when it is canceled. |

**Returns:** [IDisposable](https://learn.microsoft.com/dotnet/api/system.idisposable) — Stops the subscription when disposed; disposing it again does nothing.

<a id="E2E_LogStream_1_Watch_"></a>
<a id="E2E_LogStream_1_Watch"></a>

### Watch()


```csharp
public LogStream<T> Watch()
```


A view of the same entries holding only those that arrive after this call. Throws `UNSUPPORTED_CAPABILITY` when the engine does
not declare it.

**Returns:** [LogStream&lt;T&gt;](./)
