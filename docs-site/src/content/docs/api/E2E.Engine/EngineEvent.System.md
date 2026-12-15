---
title: "EngineEvent.System"
description: "The system the app runs on: a crash, an OS log. Upstream's { type: 'system' }."
editUrl: false
prev: false
next: false
sidebar:
  label: "EngineEvent.System"
  hidden: true
---

<a id="E2E_Engine_EngineEvent_System"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record EngineEvent.System : EngineEvent, IEquatable<EngineEvent>, IEquatable<EngineEvent.System>
```


The system the app runs on: a crash, an OS log. Upstream's `{ type: 'system' }`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [EngineEvent](/api/E2E.Engine/EngineEvent/)

**Implements:** [IEquatable&lt;EngineEvent&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [IEquatable&lt;EngineEvent.System&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/EngineEvent.cs)

## Constructors

<a id="E2E_Engine_EngineEvent_System__ctor_"></a>
<a id="E2E_Engine_EngineEvent_System__ctor_E2E_AppLogLevel_System_String_"></a>

### System(AppLogLevel, string)


```csharp
public System(AppLogLevel Level, string Text)
```


The system the app runs on: a crash, an OS log. Upstream's `{ type: 'system' }`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Level` | [AppLogLevel](/api/E2E/AppLogLevel/) | How bad the line was. |
| `Text` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The line. |

## Properties

<a id="E2E_Engine_EngineEvent_System_Level_"></a>
<a id="E2E_Engine_EngineEvent_System_Level"></a>

### Level


```csharp
public AppLogLevel Level { get; init; }
```


How bad the line was.

**Value:** [AppLogLevel](/api/E2E/AppLogLevel/)

<a id="E2E_Engine_EngineEvent_System_Text_"></a>
<a id="E2E_Engine_EngineEvent_System_Text"></a>

### Text


```csharp
public string Text { get; init; }
```


The line.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
