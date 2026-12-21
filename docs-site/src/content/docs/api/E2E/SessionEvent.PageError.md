---
title: "SessionEvent.PageError"
description: "An error nothing in the app caught. Upstream's { type: 'pageError', text, error?, screenId?, firstScreen?, traceOnly? }."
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


An error nothing in the app caught. Upstream's `{ type: 'pageError', text, error?, screenId?, firstScreen?, traceOnly? }`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [SessionEvent](/api/E2E/SessionEvent/)

**Implements:** [IEquatable&lt;SessionEvent&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [IEquatable&lt;SessionEvent.PageError&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Core/SessionEvent.cs)

## Constructors

<a id="E2E_SessionEvent_PageError__ctor_"></a>
<a id="E2E_SessionEvent_PageError__ctor_System_String_E2E_Engine_ErrorParts_System_String_System_Boolean_System_Boolean_"></a>

### PageError(string, ErrorParts?, string?, bool, bool)


```csharp
public PageError(string Text, ErrorParts? Error = null, string? ScreenId = null, bool FirstScreen = false, bool TraceOnly = false)
```


An error nothing in the app caught. Upstream's `{ type: 'pageError', text, error?, screenId?, firstScreen?, traceOnly? }`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Text` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The error, with the host's secrets redacted. |
| `Error` | [ErrorParts](/api/E2E.Engine/ErrorParts/) | The error's parts, with the host's secrets redacted. |
| `ScreenId` | [string](https://learn.microsoft.com/dotnet/api/system.string) | See [ScreenId](/api/E2E/SessionEvent.Console/#E2E_SessionEvent_Console_ScreenId). |
| `FirstScreen` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) | See [FirstScreen](/api/E2E/SessionEvent.Console/#E2E_SessionEvent_Console_FirstScreen). |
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

<a id="E2E_SessionEvent_PageError_FirstScreen_"></a>
<a id="E2E_SessionEvent_PageError_FirstScreen"></a>

### FirstScreen


```csharp
public bool FirstScreen { get; init; }
```


See [FirstScreen](/api/E2E/SessionEvent.Console/#E2E_SessionEvent_Console_FirstScreen).

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_SessionEvent_PageError_ScreenId_"></a>
<a id="E2E_SessionEvent_PageError_ScreenId"></a>

### ScreenId


```csharp
public string? ScreenId { get; init; }
```


See [ScreenId](/api/E2E/SessionEvent.Console/#E2E_SessionEvent_Console_ScreenId).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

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
