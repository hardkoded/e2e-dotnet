---
title: "AppLogEntry"
description: "One line of what the app did on its own, as an engine reports it to AppLog (upstream's AppLogEntry): console output, an exception nothing caught, a failed re..."
editUrl: false
prev: false
next: false
sidebar:
  label: "AppLogEntry"
  hidden: true
---

<a id="E2E_Engine_AppLogEntry"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record AppLogEntry : IEquatable<AppLogEntry>
```


One line of what the app did on its own, as an engine reports it to [AppLog](/api/E2E.Engine/EngineStartOptions/#E2E_Engine_EngineStartOptions_AppLog) (upstream's
`AppLogEntry`): console output, an exception nothing caught, a failed request. The harness redacts and bounds it.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;AppLogEntry&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/AppLogEntry.cs)

## Constructors

<a id="E2E_Engine_AppLogEntry__ctor_"></a>
<a id="E2E_Engine_AppLogEntry__ctor_E2E_AppLogSource_E2E_AppLogLevel_System_String_E2E_Engine_AppLogRequest_E2E_LogLocation_E2E_Engine_ErrorParts_System_String_System_Boolean_System_Boolean_System_Collections_Generic_IReadOnlyList_E2E_Engine_AppLogField__"></a>

### `AppLogEntry(AppLogSource, AppLogLevel, string, AppLogRequest?, LogLocation?, ErrorParts?, string?, bool, bool, IReadOnlyList<AppLogField>?)`


```csharp
public AppLogEntry(AppLogSource Source, AppLogLevel Level, string Text, AppLogRequest? Request = null, LogLocation? Location = null, ErrorParts? Error = null, string? ScreenId = null, bool FirstScreen = false, bool TraceOnly = false, IReadOnlyList<AppLogField>? Cut = null)
```


One line of what the app did on its own, as an engine reports it to [AppLog](/api/E2E.Engine/EngineStartOptions/#E2E_Engine_EngineStartOptions_AppLog) (upstream's
`AppLogEntry`): console output, an exception nothing caught, a failed request. The harness redacts and bounds it.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Source` | [AppLogSource](/api/E2E/AppLogSource/) | Where the line came from. |
| `Level` | [AppLogLevel](/api/E2E/AppLogLevel/) | How bad it was. |
| `Text` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The line. A blank one is dropped. |
| `Request` | [AppLogRequest](/api/E2E.Engine/AppLogRequest/) | The request a [Network](/api/E2E/AppLogSource/#E2E_AppLogSource_Network) line is about, when the engine knows it; `launch`'s `OnEvent` hears it as a [SessionEvent.Network](/api/E2E/SessionEvent.Network/). |
| `Location` | [LogLocation](/api/E2E/LogLocation/) | Where in the app's code a [Console](/api/E2E/AppLogSource/#E2E_AppLogSource_Console) entry came from. |
| `Error` | [ErrorParts](/api/E2E.Engine/ErrorParts/) | The parts of an [Error](/api/E2E/AppLogSource/#E2E_AppLogSource_Error) entry, which [Errors](/api/E2E/App/#E2E_App_Errors) returns. |
| `ScreenId` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The id of the screen it came from, for a window screen's `Logs` and `Errors`; without it, the app's views hold it alone. |
| `FirstScreen` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) | It came from the screen [FirstScreen](/api/E2E.Engine/OperationContext/#E2E_Engine_OperationContext_FirstScreen) names, for the test's own `screen`; set beside `ScreenId`. Provisional: it may change in a later release. |
| `TraceOnly` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) | For the trace page alone: [Logs](/api/E2E/App/#E2E_App_Logs) and [Errors](/api/E2E/App/#E2E_App_Errors) never hold it. |
| `Cut` | [IReadOnlyList&lt;AppLogField&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1) | The fields the session's app log route cut at their limit. The app's text can end in what looks like a cut marker, so only this says a field was cut. |

## Properties

<a id="E2E_Engine_AppLogEntry_Cut_"></a>
<a id="E2E_Engine_AppLogEntry_Cut"></a>

### Cut


```csharp
public IReadOnlyList<AppLogField>? Cut { get; init; }
```


The fields the session's app log route cut at their limit. The app's text can end in what looks like a cut marker, so only this says a field was cut.

**Value:** [IReadOnlyList&lt;AppLogField&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Engine_AppLogEntry_Error_"></a>
<a id="E2E_Engine_AppLogEntry_Error"></a>

### Error


```csharp
public ErrorParts? Error { get; init; }
```


The parts of an [Error](/api/E2E/AppLogSource/#E2E_AppLogSource_Error) entry, which [Errors](/api/E2E/App/#E2E_App_Errors) returns.

**Value:** [ErrorParts](/api/E2E.Engine/ErrorParts/)

<a id="E2E_Engine_AppLogEntry_FirstScreen_"></a>
<a id="E2E_Engine_AppLogEntry_FirstScreen"></a>

### FirstScreen


```csharp
public bool FirstScreen { get; init; }
```


It came from the screen [FirstScreen](/api/E2E.Engine/OperationContext/#E2E_Engine_OperationContext_FirstScreen) names, for the test's own `screen`; set beside `ScreenId`. Provisional: it may change in a later release.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Engine_AppLogEntry_Level_"></a>
<a id="E2E_Engine_AppLogEntry_Level"></a>

### Level


```csharp
public AppLogLevel Level { get; init; }
```


How bad it was.

**Value:** [AppLogLevel](/api/E2E/AppLogLevel/)

<a id="E2E_Engine_AppLogEntry_Location_"></a>
<a id="E2E_Engine_AppLogEntry_Location"></a>

### Location


```csharp
public LogLocation? Location { get; init; }
```


Where in the app's code a [Console](/api/E2E/AppLogSource/#E2E_AppLogSource_Console) entry came from.

**Value:** [LogLocation](/api/E2E/LogLocation/)

<a id="E2E_Engine_AppLogEntry_Request_"></a>
<a id="E2E_Engine_AppLogEntry_Request"></a>

### Request


```csharp
public AppLogRequest? Request { get; init; }
```


The request a [Network](/api/E2E/AppLogSource/#E2E_AppLogSource_Network) line is about, when the engine knows it; `launch`'s `OnEvent` hears it as a [SessionEvent.Network](/api/E2E/SessionEvent.Network/).

**Value:** [AppLogRequest](/api/E2E.Engine/AppLogRequest/)

<a id="E2E_Engine_AppLogEntry_ScreenId_"></a>
<a id="E2E_Engine_AppLogEntry_ScreenId"></a>

### ScreenId


```csharp
public string? ScreenId { get; init; }
```


The id of the screen it came from, for a window screen's `Logs` and `Errors`; without it, the app's views hold it alone.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_AppLogEntry_Source_"></a>
<a id="E2E_Engine_AppLogEntry_Source"></a>

### Source


```csharp
public AppLogSource Source { get; init; }
```


Where the line came from.

**Value:** [AppLogSource](/api/E2E/AppLogSource/)

<a id="E2E_Engine_AppLogEntry_Text_"></a>
<a id="E2E_Engine_AppLogEntry_Text"></a>

### Text


```csharp
public string Text { get; init; }
```


The line. A blank one is dropped.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_AppLogEntry_TraceOnly_"></a>
<a id="E2E_Engine_AppLogEntry_TraceOnly"></a>

### TraceOnly


```csharp
public bool TraceOnly { get; init; }
```


For the trace page alone: [Logs](/api/E2E/App/#E2E_App_Logs) and [Errors](/api/E2E/App/#E2E_App_Errors) never hold it.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)
