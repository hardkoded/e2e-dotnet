---
title: "EngineEvent.Navigation"
description: "Where the app went on its own, as one line: navigated to /login. Upstream's { type: 'navigation' }."
editUrl: false
prev: false
next: false
sidebar:
  label: "EngineEvent.Navigation"
  hidden: true
---

<a id="E2E_Engine_EngineEvent_Navigation"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record EngineEvent.Navigation : EngineEvent, IEquatable<EngineEvent>, IEquatable<EngineEvent.Navigation>
```


Where the app went on its own, as one line: `navigated to /login`. Upstream's `{ type: 'navigation' }`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [EngineEvent](/api/E2E.Engine/EngineEvent/)

**Implements:** [IEquatable&lt;EngineEvent&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [IEquatable&lt;EngineEvent.Navigation&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/EngineEvent.cs)

## Constructors

<a id="E2E_Engine_EngineEvent_Navigation__ctor_"></a>
<a id="E2E_Engine_EngineEvent_Navigation__ctor_System_String_"></a>

### Navigation(string)


```csharp
public Navigation(string Line)
```


Where the app went on its own, as one line: `navigated to /login`. Upstream's `{ type: 'navigation' }`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Line` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The line. |

## Properties

<a id="E2E_Engine_EngineEvent_Navigation_Line_"></a>
<a id="E2E_Engine_EngineEvent_Navigation_Line"></a>

### Line


```csharp
public string Line { get; init; }
```


The line.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
