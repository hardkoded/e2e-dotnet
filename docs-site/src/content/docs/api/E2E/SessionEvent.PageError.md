---
title: "SessionEvent.PageError"
description: "An error nothing in the app caught. Upstream's { type: 'pageError', text, error?, traceOnly? }."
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


An error nothing in the app caught. Upstream's `{ type: 'pageError', text, error?, traceOnly? }`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [SessionEvent](/api/E2E/SessionEvent/)

**Implements:** [IEquatable&lt;SessionEvent&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [IEquatable&lt;SessionEvent.PageError&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Core/SessionEvent.cs)

## Constructors

<a id="E2E_SessionEvent_PageError__ctor_"></a>
<a id="E2E_SessionEvent_PageError__ctor_System_String_E2E_Engine_ErrorParts_System_Boolean_"></a>

### PageError(string, ErrorParts?, bool)


```csharp
public PageError(string Text, ErrorParts? Error = null, bool TraceOnly = false)
```


An error nothing in the app caught. Upstream's `{ type: 'pageError', text, error?, traceOnly? }`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Text` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The error, with the host's secrets redacted. |
| `Error` | [ErrorParts](/api/E2E.Engine/ErrorParts/) | The error's parts, with the host's secrets redacted. |
| `TraceOnly` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) | Whether it is for the trace page alone, which [Errors](/api/E2E/App/#E2E_App_Errors) never holds. |

## Properties

<a id="E2E_SessionEvent_PageError_Error_"></a>
<a id="E2E_SessionEvent_PageError_Error"></a>

### Error


```csharp
public ErrorParts? Error { get; init; }
```


The error's parts, with the host's secrets redacted.

**Value:** [ErrorParts](/api/E2E.Engine/ErrorParts/)

<a id="E2E_SessionEvent_PageError_Text_"></a>
<a id="E2E_SessionEvent_PageError_Text"></a>

### Text


```csharp
public string Text { get; init; }
```


The error, with the host's secrets redacted.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_SessionEvent_PageError_TraceOnly_"></a>
<a id="E2E_SessionEvent_PageError_TraceOnly"></a>

### TraceOnly


```csharp
public bool TraceOnly { get; init; }
```


Whether it is for the trace page alone, which [Errors](/api/E2E/App/#E2E_App_Errors) never holds.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)
