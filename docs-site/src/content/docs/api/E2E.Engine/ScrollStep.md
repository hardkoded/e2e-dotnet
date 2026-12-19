---
title: "ScrollStep"
description: "Default step for screen.scrollUntilVisible and the agent's scroll_to: each step scrolls Distance of the container, which fits in one device drag, and Duratio..."
editUrl: false
prev: false
next: false
sidebar:
  label: "ScrollStep"
  hidden: true
---

<a id="E2E_Engine_ScrollStep"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public static class ScrollStep
```


Default step for `screen.scrollUntilVisible` and the agent's `scroll_to`: each step scrolls [Distance](#E2E_Engine_ScrollStep_Distance) of the
container, which fits in one device drag, and [Duration](#E2E_Engine_ScrollStep_Duration) limits coasting after the finger lifts. Upstream's `SCROLL_STEP`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/LocatorAction.cs)

## Fields

<a id="E2E_Engine_ScrollStep_Distance"></a>

### Distance


```csharp
public const double Distance = 0.65
```


The fraction of the container each step scrolls.

**Value:** [double](https://learn.microsoft.com/dotnet/api/system.double)

<a id="E2E_Engine_ScrollStep_Duration"></a>

### Duration


```csharp
public static readonly TimeSpan Duration
```


The length of each touch drag: 800 ms.

**Value:** [TimeSpan](https://learn.microsoft.com/dotnet/api/system.timespan)
