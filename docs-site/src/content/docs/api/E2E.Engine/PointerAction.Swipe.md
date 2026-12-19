---
title: "PointerAction.Swipe"
description: "A scroll gesture started at the point: Distance of the nearest scroll container under the point along Direction, run for Duration on a touch engine and ignor..."
editUrl: false
prev: false
next: false
sidebar:
  label: "PointerAction.Swipe"
  hidden: true
---

<a id="E2E_Engine_PointerAction_Swipe"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record PointerAction.Swipe : PointerAction, IEquatable<PointerAction>, IEquatable<PointerAction.Swipe>
```


A scroll gesture started at the point: `Distance` of the nearest scroll container under the point along
`Direction`, run for `Duration` on a touch engine and ignored by a wheel engine.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [PointerAction](/api/E2E.Engine/PointerAction/)

**Implements:** [IEquatable&lt;PointerAction&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [IEquatable&lt;PointerAction.Swipe&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/PointerAction.cs)

## Constructors

<a id="E2E_Engine_PointerAction_Swipe__ctor_"></a>
<a id="E2E_Engine_PointerAction_Swipe__ctor_E2E_Engine_ScrollDirection_System_Double_System_TimeSpan_"></a>

### Swipe(ScrollDirection, double, TimeSpan)


```csharp
public Swipe(ScrollDirection Direction, double Distance, TimeSpan Duration)
```


A scroll gesture started at the point: `Distance` of the nearest scroll container under the point along
`Direction`, run for `Duration` on a touch engine and ignored by a wheel engine.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Direction` | [ScrollDirection](/api/E2E.Engine/ScrollDirection/) |  |
| `Distance` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |
| `Duration` | [TimeSpan](https://learn.microsoft.com/dotnet/api/system.timespan) |  |

## Properties

<a id="E2E_Engine_PointerAction_Swipe_Direction_"></a>
<a id="E2E_Engine_PointerAction_Swipe_Direction"></a>

### Direction


```csharp
public ScrollDirection Direction { get; init; }
```


**Value:** [ScrollDirection](/api/E2E.Engine/ScrollDirection/)

<a id="E2E_Engine_PointerAction_Swipe_Distance_"></a>
<a id="E2E_Engine_PointerAction_Swipe_Distance"></a>

### Distance


```csharp
public double Distance { get; init; }
```


**Value:** [double](https://learn.microsoft.com/dotnet/api/system.double)

<a id="E2E_Engine_PointerAction_Swipe_Duration_"></a>
<a id="E2E_Engine_PointerAction_Swipe_Duration"></a>

### Duration


```csharp
public TimeSpan Duration { get; init; }
```


**Value:** [TimeSpan](https://learn.microsoft.com/dotnet/api/system.timespan)
