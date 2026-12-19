---
title: "LogEntry"
description: "One entry the app wrote to its console, secrets redacted (upstream's LogEntry)."
editUrl: false
prev: false
next: false
sidebar:
  label: "LogEntry"
  hidden: true
---

<a id="E2E_LogEntry"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed record LogEntry : IEquatable<LogEntry>
```


One entry the app wrote to its console, secrets redacted (upstream's `LogEntry`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;LogEntry&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Core/LogStream.cs)

## Constructors

<a id="E2E_LogEntry__ctor_"></a>
<a id="E2E_LogEntry__ctor_System_DateTimeOffset_E2E_AppLogLevel_System_String_E2E_LogLocation_"></a>

### LogEntry(DateTimeOffset, AppLogLevel, string, LogLocation?)


```csharp
public LogEntry(DateTimeOffset At, AppLogLevel Level, string Text, LogLocation? Location = null)
```


One entry the app wrote to its console, secrets redacted (upstream's `LogEntry`).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `At` | [DateTimeOffset](https://learn.microsoft.com/dotnet/api/system.datetimeoffset) | When the harness received it. |
| `Level` | [AppLogLevel](/api/E2E/AppLogLevel/) | How bad the entry is. |
| `Text` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The text, cut past 65,536 characters with a `…[cut: <n> more characters]` marker. |
| `Location` | [LogLocation](/api/E2E/LogLocation/) | Where in the app's code it came from, when the engine knows it. |

## Properties

<a id="E2E_LogEntry_At_"></a>
<a id="E2E_LogEntry_At"></a>

### At


```csharp
public DateTimeOffset At { get; init; }
```


When the harness received it.

**Value:** [DateTimeOffset](https://learn.microsoft.com/dotnet/api/system.datetimeoffset)

<a id="E2E_LogEntry_Level_"></a>
<a id="E2E_LogEntry_Level"></a>

### Level


```csharp
public AppLogLevel Level { get; init; }
```


How bad the entry is.

**Value:** [AppLogLevel](/api/E2E/AppLogLevel/)

<a id="E2E_LogEntry_Location_"></a>
<a id="E2E_LogEntry_Location"></a>

### Location


```csharp
public LogLocation? Location { get; init; }
```


Where in the app's code it came from, when the engine knows it.

**Value:** [LogLocation](/api/E2E/LogLocation/)

<a id="E2E_LogEntry_Text_"></a>
<a id="E2E_LogEntry_Text"></a>

### Text


```csharp
public string Text { get; init; }
```


The text, cut past 65,536 characters with a `…[cut: <n> more characters]` marker.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
