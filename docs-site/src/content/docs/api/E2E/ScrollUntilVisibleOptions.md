---
title: "ScrollUntilVisibleOptions"
description: "Options for Screen.ScrollUntilVisibleAsync and Locator.ScrollUntilVisibleAsync. Upstream's ScrollUntilVisibleOptions."
editUrl: false
prev: false
next: false
sidebar:
  label: "ScrollUntilVisibleOptions"
  hidden: true
---

<a id="E2E_ScrollUntilVisibleOptions"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed class ScrollUntilVisibleOptions
```


Options for `Screen.ScrollUntilVisibleAsync` and `Locator.ScrollUntilVisibleAsync`. Upstream's `ScrollUntilVisibleOptions`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Locator/Screen.cs)

## Properties

<a id="E2E_ScrollUntilVisibleOptions_Direction_"></a>
<a id="E2E_ScrollUntilVisibleOptions_Direction"></a>

### Direction


```csharp
public ScrollDirection? Direction { get; init; }
```


Which way to scroll. Defaults to [Down](/api/E2E.Engine/ScrollDirection/#E2E_Engine_ScrollDirection_Down).

**Value:** `ScrollDirection?`

<a id="E2E_ScrollUntilVisibleOptions_Distance_"></a>
<a id="E2E_ScrollUntilVisibleOptions_Distance"></a>

### Distance


```csharp
public double? Distance { get; init; }
```


Fraction of the scroll container to scroll per step, above 0 and up to 1. Defaults to 0.65.

**Value:** [double?](https://learn.microsoft.com/dotnet/api/system.double)

<a id="E2E_ScrollUntilVisibleOptions_Duration_"></a>
<a id="E2E_ScrollUntilVisibleOptions_Duration"></a>

### Duration


```csharp
public TimeSpan? Duration { get; init; }
```


Duration of each touch drag: whole milliseconds from 16 through 10000. Wheel engines ignore it. Defaults to 800 ms.

**Value:** [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan)

<a id="E2E_ScrollUntilVisibleOptions_Timeout_"></a>
<a id="E2E_ScrollUntilVisibleOptions_Timeout"></a>

### Timeout


```csharp
public TimeSpan? Timeout { get; init; }
```


How long to scroll before giving up, every swipe included. Defaults to 30 seconds.

**Value:** [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan)
