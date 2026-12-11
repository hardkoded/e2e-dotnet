---
title: "SessionEvent.Console"
description: "A line of the app's console. Upstream's { type: 'console', level, text }."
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


A line of the app's console. Upstream's `{ type: 'console', level, text }`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [SessionEvent](/api/E2E/SessionEvent/)

**Implements:** [IEquatable&lt;SessionEvent&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [IEquatable&lt;SessionEvent.Console&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Core/SessionEvent.cs)

## Constructors

<a id="E2E_SessionEvent_Console__ctor_"></a>
<a id="E2E_SessionEvent_Console__ctor_E2E_AppLogLevel_System_String_"></a>

### Console(AppLogLevel, string)


```csharp
public Console(AppLogLevel Level, string Text)
```


A line of the app's console. Upstream's `{ type: 'console', level, text }`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Level` | [AppLogLevel](/api/E2E/AppLogLevel/) | How bad the line was. |
| `Text` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The line, with the host's secrets redacted. |

## Properties

<a id="E2E_SessionEvent_Console_Level_"></a>
<a id="E2E_SessionEvent_Console_Level"></a>

### Level


```csharp
public AppLogLevel Level { get; init; }
```


How bad the line was.

**Value:** [AppLogLevel](/api/E2E/AppLogLevel/)

<a id="E2E_SessionEvent_Console_Text_"></a>
<a id="E2E_SessionEvent_Console_Text"></a>

### Text


```csharp
public string Text { get; init; }
```


The line, with the host's secrets redacted.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
