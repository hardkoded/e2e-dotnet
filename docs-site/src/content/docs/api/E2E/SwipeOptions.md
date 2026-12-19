---
title: "SwipeOptions"
description: "Options for SwipeAsync and SwipeAsync. Upstream's SwipeOptions."
editUrl: false
prev: false
next: false
sidebar:
  label: "SwipeOptions"
  hidden: true
---

<a id="E2E_SwipeOptions"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed class SwipeOptions : ActionOptions
```


Options for `SwipeAsync` and `SwipeAsync`. Upstream's `SwipeOptions`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [ActionOptions](/api/E2E/ActionOptions/)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Locator/Screen.cs)

## Properties

<a id="E2E_SwipeOptions_Direction_"></a>
<a id="E2E_SwipeOptions_Direction"></a>

### Direction


```csharp
public required ScrollDirection Direction { get; init; }
```


Which way the content moves into view, as for [ScrollDirection](/api/E2E.Engine/ScrollDirection/).

**Value:** [ScrollDirection](/api/E2E.Engine/ScrollDirection/)

<a id="E2E_SwipeOptions_Distance_"></a>
<a id="E2E_SwipeOptions_Distance"></a>

### Distance


```csharp
public double? Distance { get; init; }
```


Fraction of the target box to scroll along [Direction](#E2E_SwipeOptions_Direction), above 0 and up to 1. On a locator the box is the node itself; on
a screen the web and mobile engines target the scroll container under the screen's center. Defaults to 0.5.

**Value:** [double?](https://learn.microsoft.com/dotnet/api/system.double)

<a id="E2E_SwipeOptions_Duration_"></a>
<a id="E2E_SwipeOptions_Duration"></a>

### Duration


```csharp
public TimeSpan? Duration { get; init; }
```


Duration of each touch drag: whole milliseconds from 16 through 10000. Wheel engines ignore it. Defaults to 400 ms.

**Value:** [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan)
