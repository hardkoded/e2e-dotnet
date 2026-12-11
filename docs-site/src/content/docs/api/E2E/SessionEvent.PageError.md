---
title: "SessionEvent.PageError"
description: "An error nothing in the app caught. Upstream's { type: 'pageError', text }."
editUrl: false
prev: false
next: false
sidebar:
  label: "SessionEvent.PageError"
  hidden: true
---

<a id="E2E_SessionEvent_PageError"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed record SessionEvent.PageError : SessionEvent, IEquatable<SessionEvent>, IEquatable<SessionEvent.PageError>
```


An error nothing in the app caught. Upstream's `{ type: 'pageError', text }`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [SessionEvent](/api/E2E/SessionEvent/)

**Implements:** [IEquatable&lt;SessionEvent&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [IEquatable&lt;SessionEvent.PageError&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Core/SessionEvent.cs)

## Constructors

<a id="E2E_SessionEvent_PageError__ctor_"></a>
<a id="E2E_SessionEvent_PageError__ctor_System_String_"></a>

### PageError(string)


```csharp
public PageError(string Text)
```


An error nothing in the app caught. Upstream's `{ type: 'pageError', text }`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Text` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The error, with the host's secrets redacted. |

## Properties

<a id="E2E_SessionEvent_PageError_Text_"></a>
<a id="E2E_SessionEvent_PageError_Text"></a>

### Text


```csharp
public string Text { get; init; }
```


The error, with the host's secrets redacted.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
