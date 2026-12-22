---
title: "PointScale"
description: "How rectangles in logical points map to image pixels: by the image's width over PointWidth, by a Density on an image of Screen at that density, or as they ar..."
editUrl: false
prev: false
next: false
sidebar:
  label: "PointScale"
  hidden: true
---

<a id="E2E_Mobile_PointScale"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public abstract record PointScale : IEquatable<PointScale>
```


How rectangles in logical points map to image pixels: by the image's width over [PointWidth](/api/E2E.Mobile/PointScale.ByWidth/#E2E_Mobile_PointScale_ByWidth_PointWidth), by a
[Density](/api/E2E.Mobile/PointScale.ByDensity/#E2E_Mobile_PointScale_ByDensity_Density) on an image of [Screen](/api/E2E.Mobile/PointScale.ByDensity/#E2E_Mobile_PointScale_ByDensity_Screen) at that density, or as they are on an image at least the size of
the [Screen](/api/E2E.Mobile/PointScale.Physical/#E2E_Mobile_PointScale_Physical_Screen). Upstream's `PointScale` union of `png.ts`, as a closed set of records.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;PointScale&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

**Derived:** [PointScale.ByDensity](/api/E2E.Mobile/PointScale.ByDensity/), [PointScale.ByWidth](/api/E2E.Mobile/PointScale.ByWidth/), [PointScale.Physical](/api/E2E.Mobile/PointScale.Physical/)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/ScreenshotMasking.cs)
