---
title: "EngineEvent.Console"
description: "A line of the app's console. Upstream's { type: 'console' }."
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


A line of the app's console. Upstream's `{ type: 'console' }`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [EngineEvent](/api/E2E.Engine/EngineEvent/)

**Implements:** [IEquatable&lt;EngineEvent&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [IEquatable&lt;EngineEvent.Console&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/EngineEvent.cs)

## Constructors

<a id="E2E_Engine_EngineEvent_Console__ctor_"></a>
<a id="E2E_Engine_EngineEvent_Console__ctor_E2E_AppLogLevel_System_String_"></a>

### Console(AppLogLevel, string)


```csharp
public Console(AppLogLevel Level, string Text)
```


A line of the app's console. Upstream's `{ type: 'console' }`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Level` | [AppLogLevel](/api/E2E/AppLogLevel/) | How bad the line was. |
| `Text` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The line. |

## Properties

<a id="E2E_Engine_EngineEvent_Console_Level_"></a>
<a id="E2E_Engine_EngineEvent_Console_Level"></a>

### Level


```csharp
public AppLogLevel Level { get; init; }
```


How bad the line was.

**Value:** [AppLogLevel](/api/E2E/AppLogLevel/)

<a id="E2E_Engine_EngineEvent_Console_Text_"></a>
<a id="E2E_Engine_EngineEvent_Console_Text"></a>

### Text


```csharp
public string Text { get; init; }
```


The line.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
