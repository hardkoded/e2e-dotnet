---
title: "SessionEvent.Failure"
description: "A failure on a path no call awaited, such as a throwing route handler; the session's close fails with it. Upstream's { type: 'error', error }."
editUrl: false
prev: false
next: false
sidebar:
  label: "SessionEvent.Failure"
  hidden: true
---

<a id="E2E_SessionEvent_Failure"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed record SessionEvent.Failure : SessionEvent, IEquatable<SessionEvent>, IEquatable<SessionEvent.Failure>
```


A failure on a path no call awaited, such as a throwing route handler; the session's close fails with it. Upstream's `{ type: 'error', error }`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [SessionEvent](/api/E2E/SessionEvent/)

**Implements:** [IEquatable&lt;SessionEvent&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [IEquatable&lt;SessionEvent.Failure&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Core/SessionEvent.cs)

## Constructors

<a id="E2E_SessionEvent_Failure__ctor_"></a>
<a id="E2E_SessionEvent_Failure__ctor_System_Exception_"></a>

### Failure(Exception)


```csharp
public Failure(Exception Cause)
```


A failure on a path no call awaited, such as a throwing route handler; the session's close fails with it. Upstream's `{ type: 'error', error }`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Cause` | [Exception](https://learn.microsoft.com/dotnet/api/system.exception) | The failure as a program hears it: its code, and its message with the host's secrets redacted. Its inner exception is dropped. |

## Properties

<a id="E2E_SessionEvent_Failure_Cause_"></a>
<a id="E2E_SessionEvent_Failure_Cause"></a>

### Cause


```csharp
public Exception Cause { get; init; }
```


The failure as a program hears it: its code, and its message with the host's secrets redacted. Its inner exception is dropped.

**Value:** [Exception](https://learn.microsoft.com/dotnet/api/system.exception)
