---
title: "SessionEvent.Notice"
description: "Progress such as provisioning, downloads, and device leases. Upstream's { type: 'notice', message }."
editUrl: false
prev: false
next: false
sidebar:
  label: "SessionEvent.Notice"
  hidden: true
---

<a id="E2E_SessionEvent_Notice"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed record SessionEvent.Notice : SessionEvent, IEquatable<SessionEvent>, IEquatable<SessionEvent.Notice>
```


Progress such as provisioning, downloads, and device leases. Upstream's `{ type: 'notice', message }`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [SessionEvent](/api/E2E/SessionEvent/)

**Implements:** [IEquatable&lt;SessionEvent&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [IEquatable&lt;SessionEvent.Notice&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Core/SessionEvent.cs)

## Constructors

<a id="E2E_SessionEvent_Notice__ctor_"></a>
<a id="E2E_SessionEvent_Notice__ctor_System_String_"></a>

### Notice(string)


```csharp
public Notice(string Message)
```


Progress such as provisioning, downloads, and device leases. Upstream's `{ type: 'notice', message }`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Message` | [string](https://learn.microsoft.com/dotnet/api/system.string) | One line, with the host's secrets redacted. |

## Properties

<a id="E2E_SessionEvent_Notice_Message_"></a>
<a id="E2E_SessionEvent_Notice_Message"></a>

### Message


```csharp
public string Message { get; init; }
```


One line, with the host's secrets redacted.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
