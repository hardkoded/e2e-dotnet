---
title: "EngineEvent.Console"
description: "A line of the app's console. It is what Logs and Logs read on a handle that declares Logs, unless it is TraceOnly. A malformed one is dropped whole. Upstream..."
editUrl: false
prev: false
next: false
sidebar:
  label: "EngineEvent.Console"
  hidden: true
---

<a id="E2E_Engine_EngineEvent_Console"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record EngineEvent.Console : EngineEvent, IEquatable<EngineEvent>, IEquatable<EngineEvent.Console>
```


A line of the app's console. It is what [Logs](/api/E2E/App/#E2E_App_Logs) and [Logs](/api/E2E/WindowScreen/#E2E_WindowScreen_Logs) read on a handle that declares
[Logs](/api/E2E.Engine/EngineCapabilities/#E2E_Engine_EngineCapabilities_Logs), unless it is `TraceOnly`. A malformed one is dropped whole. Upstream's `{ type: 'console' }`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [EngineEvent](/api/E2E.Engine/EngineEvent/)

**Implements:** [IEquatable&lt;EngineEvent&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [IEquatable&lt;EngineEvent.Console&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/EngineEvent.cs)

## Constructors

<a id="E2E_Engine_EngineEvent_Console__ctor_"></a>
<a id="E2E_Engine_EngineEvent_Console__ctor_E2E_AppLogLevel_System_String_E2E_LogLocation_System_String_System_Boolean_System_Boolean_"></a>

### Console(AppLogLevel, string, LogLocation?, string?, bool, bool)


```csharp
public Console(AppLogLevel Level, string Text, LogLocation? Location = null, string? ScreenId = null, bool FirstScreen = false, bool TraceOnly = false)
```


A line of the app's console. It is what [Logs](/api/E2E/App/#E2E_App_Logs) and [Logs](/api/E2E/WindowScreen/#E2E_WindowScreen_Logs) read on a handle that declares
[Logs](/api/E2E.Engine/EngineCapabilities/#E2E_Engine_EngineCapabilities_Logs), unless it is `TraceOnly`. A malformed one is dropped whole. Upstream's `{ type: 'console' }`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Level` | [AppLogLevel](/api/E2E/AppLogLevel/) | [Debug](/api/E2E/AppLogLevel/#E2E_AppLogLevel_Debug) reaches [Logs](/api/E2E/App/#E2E_App_Logs) only: the trace page leaves it out. |
| `Text` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The whole line, such as `TypeError: x is undefined`. The trace clips it; [Logs](/api/E2E/App/#E2E_App_Logs) cuts it past 65,536 characters. |
| `Location` | [LogLocation](/api/E2E/LogLocation/) | Where in the app's code it came from. |
| `ScreenId` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The id of the screen it came from, for [Logs](/api/E2E/WindowScreen/#E2E_WindowScreen_Logs); without it, only [Logs](/api/E2E/App/#E2E_App_Logs) holds it. An event that uses [FirstScreen](/api/E2E.Engine/OperationContext/#E2E_Engine_OperationContext_FirstScreen) here is dropped. |
| `FirstScreen` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) | It came from the screen [FirstScreen](/api/E2E.Engine/OperationContext/#E2E_Engine_OperationContext_FirstScreen) names, for the test's own `screen`. Set it beside [ScreenId](#E2E_Engine_EngineEvent_Console_ScreenId) on every event of that screen; without [ScreenId](#E2E_Engine_EngineEvent_Console_ScreenId), the event is dropped. Provisional: it may change in a later release. |
| `TraceOnly` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) | It is for the trace page alone, such as a notice of the engine's own: [Logs](/api/E2E/App/#E2E_App_Logs) never holds it. |

## Properties

<a id="E2E_Engine_EngineEvent_Console_FirstScreen_"></a>
<a id="E2E_Engine_EngineEvent_Console_FirstScreen"></a>

### FirstScreen


```csharp
public bool FirstScreen { get; init; }
```


It came from the screen [FirstScreen](/api/E2E.Engine/OperationContext/#E2E_Engine_OperationContext_FirstScreen) names, for the test's own `screen`. Set it beside [ScreenId](#E2E_Engine_EngineEvent_Console_ScreenId) on every event of that screen; without [ScreenId](#E2E_Engine_EngineEvent_Console_ScreenId), the event is dropped. Provisional: it may change in a later release.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Engine_EngineEvent_Console_Level_"></a>
<a id="E2E_Engine_EngineEvent_Console_Level"></a>

### Level


```csharp
public AppLogLevel Level { get; init; }
```


[Debug](/api/E2E/AppLogLevel/#E2E_AppLogLevel_Debug) reaches [Logs](/api/E2E/App/#E2E_App_Logs) only: the trace page leaves it out.

**Value:** [AppLogLevel](/api/E2E/AppLogLevel/)

<a id="E2E_Engine_EngineEvent_Console_Location_"></a>
<a id="E2E_Engine_EngineEvent_Console_Location"></a>

### Location


```csharp
public LogLocation? Location { get; init; }
```


Where in the app's code it came from.

**Value:** [LogLocation](/api/E2E/LogLocation/)

<a id="E2E_Engine_EngineEvent_Console_ScreenId_"></a>
<a id="E2E_Engine_EngineEvent_Console_ScreenId"></a>

### ScreenId


```csharp
public string? ScreenId { get; init; }
```


The id of the screen it came from, for [Logs](/api/E2E/WindowScreen/#E2E_WindowScreen_Logs); without it, only [Logs](/api/E2E/App/#E2E_App_Logs) holds it. An event that uses [FirstScreen](/api/E2E.Engine/OperationContext/#E2E_Engine_OperationContext_FirstScreen) here is dropped.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_EngineEvent_Console_Text_"></a>
<a id="E2E_Engine_EngineEvent_Console_Text"></a>

### Text


```csharp
public string Text { get; init; }
```


The whole line, such as `TypeError: x is undefined`. The trace clips it; [Logs](/api/E2E/App/#E2E_App_Logs) cuts it past 65,536 characters.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_EngineEvent_Console_TraceOnly_"></a>
<a id="E2E_Engine_EngineEvent_Console_TraceOnly"></a>

### TraceOnly


```csharp
public bool TraceOnly { get; init; }
```


It is for the trace page alone, such as a notice of the engine's own: [Logs](/api/E2E/App/#E2E_App_Logs) never holds it.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)
