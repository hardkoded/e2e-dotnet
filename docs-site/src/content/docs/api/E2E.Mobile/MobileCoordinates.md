---
title: "MobileCoordinates"
description: "The unit of element boxes, the viewport, and points on Android. Upstream's coordinates option of mobile(), 'dp' | 'px'."
editUrl: false
prev: false
next: false
sidebar:
  label: "MobileCoordinates"
  hidden: true
---

<a id="E2E_Mobile_MobileCoordinates"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public enum MobileCoordinates
```


The unit of element boxes, the viewport, and points on Android. Upstream's `coordinates` option of `mobile()`, `'dp' | 'px'`.

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/MobileOptions.cs)

## Fields

<a id="E2E_Mobile_MobileCoordinates_Dp"></a>

### Dp


```csharp
Dp = 0
```


Density-independent pixels, like points on iOS. The default on Android.

**Value:** [MobileCoordinates](./)

<a id="E2E_Mobile_MobileCoordinates_Px"></a>

### Px


```csharp
Px = 1
```


The screen's physical pixels, for a device that reports no display density, an agent-device daemon older than 0.21.47, or a suite written in physical pixels.

**Value:** [MobileCoordinates](./)
