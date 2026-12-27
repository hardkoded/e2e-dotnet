---
title: "LocatorAction.Swipe"
description: "Scrolls a box Distance along Direction: the node's own box, or the scroll container under the viewport's center for the root. Distance is a fraction above 0..."
editUrl: false
prev: false
next: false
sidebar:
  label: "LocatorAction.Swipe"
  hidden: true
---

<a id="E2E_Engine_LocatorAction_Swipe"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record LocatorAction.Swipe : LocatorAction, IEquatable<LocatorAction>, IEquatable<LocatorAction.Swipe>
```


Scrolls a box `Distance` along `Direction`: the node's own box, or the scroll container under the
viewport's center for the root. `Distance` is a fraction above 0 and up to 1; touch engines may split a long
distance into multiple drags. `Duration` is the length of each touch drag, which wheel engines ignore.
`Continuation` is set after rechecking the target on repeat viewport swipes in `Screen.ScrollUntilVisibleAsync` or a
replayed `scroll_to` text search: an engine can use it to shorten the wait between swipes. A replay sets it only after a complete
screen read shows a new page of content. The first swipe, standalone swipes, and swipes on a specific list leave it
false (upstream's `continuation?: true`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [LocatorAction](/api/E2E.Engine/LocatorAction/)

**Implements:** [IEquatable&lt;LocatorAction&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [IEquatable&lt;LocatorAction.Swipe&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/LocatorAction.cs)

## Constructors

<a id="E2E_Engine_LocatorAction_Swipe__ctor_"></a>
<a id="E2E_Engine_LocatorAction_Swipe__ctor_E2E_Engine_ScrollDirection_System_Double_System_TimeSpan_System_Boolean_"></a>

### Swipe(ScrollDirection, double, TimeSpan, bool)


```csharp
public Swipe(ScrollDirection Direction, double Distance, TimeSpan Duration, bool Continuation = false)
```


Scrolls a box `Distance` along `Direction`: the node's own box, or the scroll container under the
viewport's center for the root. `Distance` is a fraction above 0 and up to 1; touch engines may split a long
distance into multiple drags. `Duration` is the length of each touch drag, which wheel engines ignore.
`Continuation` is set after rechecking the target on repeat viewport swipes in `Screen.ScrollUntilVisibleAsync` or a
replayed `scroll_to` text search: an engine can use it to shorten the wait between swipes. A replay sets it only after a complete
screen read shows a new page of content. The first swipe, standalone swipes, and swipes on a specific list leave it
false (upstream's `continuation?: true`).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Direction` | [ScrollDirection](/api/E2E.Engine/ScrollDirection/) |  |
| `Distance` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |
| `Duration` | [TimeSpan](https://learn.microsoft.com/dotnet/api/system.timespan) |  |
| `Continuation` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) |  |

## Properties

<a id="E2E_Engine_LocatorAction_Swipe_Continuation_"></a>
<a id="E2E_Engine_LocatorAction_Swipe_Continuation"></a>

### Continuation


```csharp
public bool Continuation { get; init; }
```


**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Engine_LocatorAction_Swipe_Direction_"></a>
<a id="E2E_Engine_LocatorAction_Swipe_Direction"></a>

### Direction


```csharp
public ScrollDirection Direction { get; init; }
```


**Value:** [ScrollDirection](/api/E2E.Engine/ScrollDirection/)

<a id="E2E_Engine_LocatorAction_Swipe_Distance_"></a>
<a id="E2E_Engine_LocatorAction_Swipe_Distance"></a>

### Distance


```csharp
public double Distance { get; init; }
```


**Value:** [double](https://learn.microsoft.com/dotnet/api/system.double)

<a id="E2E_Engine_LocatorAction_Swipe_Duration_"></a>
<a id="E2E_Engine_LocatorAction_Swipe_Duration"></a>

### Duration


```csharp
public TimeSpan Duration { get; init; }
```


**Value:** [TimeSpan](https://learn.microsoft.com/dotnet/api/system.timespan)
