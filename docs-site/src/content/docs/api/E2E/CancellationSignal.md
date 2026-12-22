---
title: "CancellationSignal"
description: ".NET-only: a token source that carries a cancel reason, standing in for upstream's AbortController and AbortSignal.reason. A CancellationToken carries no rea..."
editUrl: false
prev: false
next: false
sidebar:
  label: "CancellationSignal"
  hidden: true
---

<a id="E2E_CancellationSignal"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed class CancellationSignal : IDisposable
```


.NET-only: a token source that carries a cancel reason, standing in for upstream's `AbortController` and `AbortSignal.reason`.
A [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) carries no reason of its own. Cancel through this signal and pass [Token](#E2E_CancellationSignal_Token) to a call: when an e2e
request aborts with an [APIRequestError](/api/E2E/APIRequestError/), its [InnerException](https://learn.microsoft.com/dotnet/api/system.exception.innerexception) holds the reason by identity, and e2e's failure messages and reports leave it out.
Keep the signal alive until the calls using it finish: dispose it after they settle, and note that logging the raw exception can still show
the reason through [InnerException](https://learn.microsoft.com/dotnet/api/system.exception.innerexception).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IDisposable](https://learn.microsoft.com/dotnet/api/system.idisposable)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Run/CancellationSignal.cs)

## Constructors

<a id="E2E_CancellationSignal__ctor_"></a>
<a id="E2E_CancellationSignal__ctor"></a>

### CancellationSignal()


```csharp
public CancellationSignal()
```


Creates a signal that aborts only when cancelled through [Cancel(Exception)](#E2E_CancellationSignal_Cancel_System_Exception_).

## Properties

<a id="E2E_CancellationSignal_Reason_"></a>
<a id="E2E_CancellationSignal_Reason"></a>

### Reason


```csharp
public Exception? Reason { get; }
```


The reason the signal was cancelled with: the one passed to [Cancel(Exception)](#E2E_CancellationSignal_Cancel_System_Exception_), or the [TimeoutException](https://learn.microsoft.com/dotnet/api/system.timeoutexception) of
[Timeout(TimeSpan)](#E2E_CancellationSignal_Timeout_System_TimeSpan_). Null while the signal has not aborted, or when it was cancelled with no reason.

**Value:** [Exception](https://learn.microsoft.com/dotnet/api/system.exception)

<a id="E2E_CancellationSignal_Token_"></a>
<a id="E2E_CancellationSignal_Token"></a>

### Token


```csharp
public CancellationToken Token { get; }
```


The token to hand to a call.

**Value:** [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken)

## Methods

<a id="E2E_CancellationSignal_Aborted_"></a>
<a id="E2E_CancellationSignal_Aborted_System_Exception_"></a>

### Aborted(Exception?)


```csharp
public static CancellationSignal Aborted(Exception? reason = null)
```


A signal that aborts with `reason`, before any call starts (upstream's `AbortSignal.abort(reason)`).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `reason` | [Exception](https://learn.microsoft.com/dotnet/api/system.exception) |  |

**Returns:** [CancellationSignal](./)

<a id="E2E_CancellationSignal_Cancel_"></a>
<a id="E2E_CancellationSignal_Cancel_System_Exception_"></a>

### Cancel(Exception?)


```csharp
public void Cancel(Exception? reason = null)
```


Cancels the signal, keeping `reason` for the calls it aborts. The first cancel wins, through this call or a
[Timeout(TimeSpan)](#E2E_CancellationSignal_Timeout_System_TimeSpan_) deadline, and its reason is recorded before cancellation becomes observable. A concurrent cancel returns once
the token is cancelled, without waiting for the callbacks of the winning cancel.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `reason` | [Exception](https://learn.microsoft.com/dotnet/api/system.exception) |  |

<a id="E2E_CancellationSignal_Dispose_"></a>
<a id="E2E_CancellationSignal_Dispose"></a>

### Dispose()


```csharp
public void Dispose()
```


Disposes the signal; while any cancel is in flight, cleanup is deferred to the last cancel's finally.

<a id="E2E_CancellationSignal_Timeout_"></a>
<a id="E2E_CancellationSignal_Timeout_System_TimeSpan_"></a>

### Timeout(TimeSpan)


```csharp
public static CancellationSignal Timeout(TimeSpan timeout)
```


A signal that aborts after `timeout` with a [TimeoutException](https://learn.microsoft.com/dotnet/api/system.timeoutexception) (upstream's `AbortSignal.timeout`).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `timeout` | [TimeSpan](https://learn.microsoft.com/dotnet/api/system.timespan) |  |

**Returns:** [CancellationSignal](./)
