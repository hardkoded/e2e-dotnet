---
title: "EngineEvent.Console"
description: "A line of the app's console. It is what Logs reads on a handle that declares Logs, unless it is TraceOnly. A malformed one is dropped whole. Upstream's { typ..."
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


A line of the app's console. It is what [Logs](/api/E2E/App/#E2E_App_Logs) reads on a handle that declares [Logs](/api/E2E.Engine/EngineCapabilities/#E2E_Engine_EngineCapabilities_Logs),
unless it is `TraceOnly`. A malformed one is dropped whole. Upstream's `{ type: 'console' }`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [EngineEvent](/api/E2E.Engine/EngineEvent/)

**Implements:** [IEquatable&lt;EngineEvent&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [IEquatable&lt;EngineEvent.Console&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/EngineEvent.cs)

## Constructors

<a id="E2E_Engine_EngineEvent_Console__ctor_"></a>
<a id="E2E_Engine_EngineEvent_Console__ctor_E2E_AppLogLevel_System_String_E2E_LogLocation_System_Boolean_"></a>

### Console(AppLogLevel, string, LogLocation?, bool)


```csharp
public Console(AppLogLevel Level, string Text, LogLocation? Location = null, bool TraceOnly = false)
```


A line of the app's console. It is what [Logs](/api/E2E/App/#E2E_App_Logs) reads on a handle that declares [Logs](/api/E2E.Engine/EngineCapabilities/#E2E_Engine_EngineCapabilities_Logs),
unless it is `TraceOnly`. A malformed one is dropped whole. Upstream's `{ type: 'console' }`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Level` | [AppLogLevel](/api/E2E/AppLogLevel/) | [Debug](/api/E2E/AppLogLevel/#E2E_AppLogLevel_Debug) reaches [Logs](/api/E2E/App/#E2E_App_Logs) only: the trace page leaves it out. |
| `Text` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The whole line, such as `TypeError: x is undefined`. The trace clips it; [Logs](/api/E2E/App/#E2E_App_Logs) cuts it past 65,536 characters. |
| `Location` | [LogLocation](/api/E2E/LogLocation/) | Where in the app's code it came from. |
| `TraceOnly` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) | It is for the trace page alone, such as a notice of the engine's own: [Logs](/api/E2E/App/#E2E_App_Logs) never holds it. |

## Properties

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
