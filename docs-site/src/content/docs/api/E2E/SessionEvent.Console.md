---
title: "SessionEvent.Console"
description: "A line of the app's console. Upstream's { type: 'console', level, text, location?, screenId?, firstScreen?, traceOnly? }."
editUrl: false
prev: false
next: false
sidebar:
  label: "SessionEvent.Console"
  hidden: true
---

<a id="E2E_SessionEvent_Console"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed record SessionEvent.Console : SessionEvent, IEquatable<SessionEvent>, IEquatable<SessionEvent.Console>
```


A line of the app's console. Upstream's `{ type: 'console', level, text, location?, screenId?, firstScreen?, traceOnly? }`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [SessionEvent](/api/E2E/SessionEvent/)

**Implements:** [IEquatable&lt;SessionEvent&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [IEquatable&lt;SessionEvent.Console&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Core/SessionEvent.cs)

## Constructors

<a id="E2E_SessionEvent_Console__ctor_"></a>
<a id="E2E_SessionEvent_Console__ctor_E2E_AppLogLevel_System_String_E2E_LogLocation_System_String_System_Boolean_System_Boolean_"></a>

### Console(AppLogLevel, string, LogLocation?, string?, bool, bool)


```csharp
public Console(AppLogLevel Level, string Text, LogLocation? Location = null, string? ScreenId = null, bool FirstScreen = false, bool TraceOnly = false)
```


A line of the app's console. Upstream's `{ type: 'console', level, text, location?, screenId?, firstScreen?, traceOnly? }`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Level` | [AppLogLevel](/api/E2E/AppLogLevel/) | How bad the line was; [Debug](/api/E2E/AppLogLevel/#E2E_AppLogLevel_Debug) is a `console.debug()` or `console.trace()` message. |
| `Text` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The whole line, with the host's secrets redacted. |
| `Location` | [LogLocation](/api/E2E/LogLocation/) | Where in the app's code it came from, with the host's secrets redacted. |
| `ScreenId` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The id of the screen it came from, for a window screen's logs; without it, only the app's logs hold it. |
| `FirstScreen` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) | It came from the screen [FirstScreen](/api/E2E.Engine/OperationContext/#E2E_Engine_OperationContext_FirstScreen) names, for the test's own `screen`. |
| `TraceOnly` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) | Whether it is for the trace page alone, which [Logs](/api/E2E/App/#E2E_App_Logs) never holds. |

## Properties

<a id="E2E_SessionEvent_Console_FirstScreen_"></a>
<a id="E2E_SessionEvent_Console_FirstScreen"></a>

### FirstScreen


```csharp
public bool FirstScreen { get; init; }
```


It came from the screen [FirstScreen](/api/E2E.Engine/OperationContext/#E2E_Engine_OperationContext_FirstScreen) names, for the test's own `screen`.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_SessionEvent_Console_Level_"></a>
<a id="E2E_SessionEvent_Console_Level"></a>

### Level


```csharp
public AppLogLevel Level { get; init; }
```


How bad the line was; [Debug](/api/E2E/AppLogLevel/#E2E_AppLogLevel_Debug) is a `console.debug()` or `console.trace()` message.

**Value:** [AppLogLevel](/api/E2E/AppLogLevel/)

<a id="E2E_SessionEvent_Console_Location_"></a>
<a id="E2E_SessionEvent_Console_Location"></a>

### Location


```csharp
public LogLocation? Location { get; init; }
```


Where in the app's code it came from, with the host's secrets redacted.

**Value:** [LogLocation](/api/E2E/LogLocation/)

<a id="E2E_SessionEvent_Console_ScreenId_"></a>
<a id="E2E_SessionEvent_Console_ScreenId"></a>

### ScreenId


```csharp
public string? ScreenId { get; init; }
```


The id of the screen it came from, for a window screen's logs; without it, only the app's logs hold it.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_SessionEvent_Console_Text_"></a>
<a id="E2E_SessionEvent_Console_Text"></a>

### Text


```csharp
public string Text { get; init; }
```


The whole line, with the host's secrets redacted.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_SessionEvent_Console_TraceOnly_"></a>
<a id="E2E_SessionEvent_Console_TraceOnly"></a>

### TraceOnly


```csharp
public bool TraceOnly { get; init; }
```


Whether it is for the trace page alone, which [Logs](/api/E2E/App/#E2E_App_Logs) never holds.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)
