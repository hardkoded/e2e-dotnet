---
title: "EngineEvent.PageError"
description: "An error nothing in the app caught. It is what Errors and Errors read on a handle that declares Errors, unless it is TraceOnly. A malformed one is dropped wh..."
editUrl: false
prev: false
next: false
sidebar:
  label: "EngineEvent.PageError"
  hidden: true
---

<a id="E2E_Engine_EngineEvent_PageError"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record EngineEvent.PageError : EngineEvent, IEquatable<EngineEvent>, IEquatable<EngineEvent.PageError>
```


An error nothing in the app caught. It is what [Errors](/api/E2E/App/#E2E_App_Errors) and [Errors](/api/E2E/WindowScreen/#E2E_WindowScreen_Errors) read on a handle that
declares [Errors](/api/E2E.Engine/EngineCapabilities/#E2E_Engine_EngineCapabilities_Errors), unless it is `TraceOnly`. A malformed one is dropped whole. Upstream's `{ type: 'pageError' }`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [EngineEvent](/api/E2E.Engine/EngineEvent/)

**Implements:** [IEquatable&lt;EngineEvent&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [IEquatable&lt;EngineEvent.PageError&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/EngineEvent.cs)

## Constructors

<a id="E2E_Engine_EngineEvent_PageError__ctor_"></a>
<a id="E2E_Engine_EngineEvent_PageError__ctor_System_String_E2E_Engine_ErrorParts_System_String_System_Boolean_System_Boolean_"></a>

### PageError(string?, ErrorParts?, string?, bool, bool)


```csharp
public PageError(string? Text = null, ErrorParts? Error = null, string? ScreenId = null, bool FirstScreen = false, bool TraceOnly = false)
```


An error nothing in the app caught. It is what [Errors](/api/E2E/App/#E2E_App_Errors) and [Errors](/api/E2E/WindowScreen/#E2E_WindowScreen_Errors) read on a handle that
declares [Errors](/api/E2E.Engine/EngineCapabilities/#E2E_Engine_EngineCapabilities_Errors), unless it is `TraceOnly`. A malformed one is dropped whole. Upstream's `{ type: 'pageError' }`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Text` | [string](https://learn.microsoft.com/dotnet/api/system.string) | One line for the trace. With `Error`, it may be left out: the trace then shows the error's `name: message` and the top frame of its stack. |
| `Error` | [ErrorParts](/api/E2E.Engine/ErrorParts/) | The error's parts, which [Errors](/api/E2E/App/#E2E_App_Errors) returns; without them its message is `Text`, and its name and stack are empty. |
| `ScreenId` | [string](https://learn.microsoft.com/dotnet/api/system.string) | See [ScreenId](/api/E2E.Engine/EngineEvent.Console/#E2E_Engine_EngineEvent_Console_ScreenId). |
| `FirstScreen` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) | See [FirstScreen](/api/E2E.Engine/EngineEvent.Console/#E2E_Engine_EngineEvent_Console_FirstScreen). |
| `TraceOnly` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) | It is for the trace page alone: [Errors](/api/E2E/App/#E2E_App_Errors) never holds it. |

## Properties

<a id="E2E_Engine_EngineEvent_PageError_Error_"></a>
<a id="E2E_Engine_EngineEvent_PageError_Error"></a>

### Error


```csharp
public ErrorParts? Error { get; init; }
```


The error's parts, which [Errors](/api/E2E/App/#E2E_App_Errors) returns; without them its message is `Text`, and its name and stack are empty.

**Value:** [ErrorParts](/api/E2E.Engine/ErrorParts/)

<a id="E2E_Engine_EngineEvent_PageError_FirstScreen_"></a>
<a id="E2E_Engine_EngineEvent_PageError_FirstScreen"></a>

### FirstScreen


```csharp
public bool FirstScreen { get; init; }
```


See [FirstScreen](/api/E2E.Engine/EngineEvent.Console/#E2E_Engine_EngineEvent_Console_FirstScreen).

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Engine_EngineEvent_PageError_ScreenId_"></a>
<a id="E2E_Engine_EngineEvent_PageError_ScreenId"></a>

### ScreenId


```csharp
public string? ScreenId { get; init; }
```


See [ScreenId](/api/E2E.Engine/EngineEvent.Console/#E2E_Engine_EngineEvent_Console_ScreenId).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_EngineEvent_PageError_Text_"></a>
<a id="E2E_Engine_EngineEvent_PageError_Text"></a>

### Text


```csharp
public string? Text { get; init; }
```


One line for the trace. With `Error`, it may be left out: the trace then shows the error's `name: message` and the top frame of its stack.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_EngineEvent_PageError_TraceOnly_"></a>
<a id="E2E_Engine_EngineEvent_PageError_TraceOnly"></a>

### TraceOnly


```csharp
public bool TraceOnly { get; init; }
```


It is for the trace page alone: [Errors](/api/E2E/App/#E2E_App_Errors) never holds it.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)
