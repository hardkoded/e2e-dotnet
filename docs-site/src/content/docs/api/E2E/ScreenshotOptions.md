---
title: "ScreenshotOptions"
description: "Options of ToHaveScreenshotAsync."
editUrl: false
prev: false
next: false
sidebar:
  label: "ScreenshotOptions"
  hidden: true
---

<a id="E2E_ScreenshotOptions"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed class ScreenshotOptions
```


Options of `ToHaveScreenshotAsync`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Expect/ScreenshotOptions.cs)

## Properties

<a id="E2E_ScreenshotOptions_Mask_"></a>
<a id="E2E_ScreenshotOptions_Mask"></a>

### Mask


```csharp
public IReadOnlyList<Locator>? Mask { get; init; }
```


Locators painted over before comparing, for content that changes from run to run. On the web and Electron, a hidden match that keeps
its box is painted over too, unless it is inside a frame.

**Value:** [IReadOnlyList&lt;Locator&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_ScreenshotOptions_MaskColor_"></a>
<a id="E2E_ScreenshotOptions_MaskColor"></a>

### MaskColor


```csharp
public string? MaskColor { get; init; }
```


Color of the [Mask](#E2E_ScreenshotOptions_Mask) boxes and [MaskRegions](#E2E_ScreenshotOptions_MaskRegions), written `#rrggbb`. Default `#ff00ff`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_ScreenshotOptions_MaskRegions_"></a>
<a id="E2E_ScreenshotOptions_MaskRegions"></a>

### MaskRegions


```csharp
public IReadOnlyList<ScreenshotClip>? MaskRegions { get; init; }
```


Rectangles painted over before comparing, for content no locator reaches, such as a part of a canvas. Measured as `Clip` is:
in CSS pixels from the viewport's top-left corner, or the page's with `FullPage`, never from the clip's or the locator's box.
Painted beside [Mask](#E2E_ScreenshotOptions_Mask)'s boxes, after the engine masks secure fields; the part outside the screenshot is left out.

**Value:** [IReadOnlyList&lt;ScreenshotClip&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_ScreenshotOptions_MaxDiffPixelRatio_"></a>
<a id="E2E_ScreenshotOptions_MaxDiffPixelRatio"></a>

### MaxDiffPixelRatio


```csharp
public double? MaxDiffPixelRatio { get; init; }
```


What share of the pixels may differ, from 0 to 1. Default 0, or the config's `expect.toHaveScreenshot.maxDiffPixelRatio` when the call sets no [MaxDiffPixels](#E2E_ScreenshotOptions_MaxDiffPixels) either. With [MaxDiffPixels](#E2E_ScreenshotOptions_MaxDiffPixels) also set, the smaller count wins.

**Value:** [double?](https://learn.microsoft.com/dotnet/api/system.double)

<a id="E2E_ScreenshotOptions_MaxDiffPixels_"></a>
<a id="E2E_ScreenshotOptions_MaxDiffPixels"></a>

### MaxDiffPixels


```csharp
public int? MaxDiffPixels { get; init; }
```


How many pixels may differ. Default 0, or the config's `expect.toHaveScreenshot.maxDiffPixels` when the call sets no [MaxDiffPixelRatio](#E2E_ScreenshotOptions_MaxDiffPixelRatio) either.

**Value:** [int?](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_ScreenshotOptions_Scale_"></a>
<a id="E2E_ScreenshotOptions_Scale"></a>

### Scale


```csharp
public ScreenshotScale? Scale { get; init; }
```


Pixel density of the captured image: [Css](/api/E2E/ScreenshotScale/#E2E_ScreenshotScale_Css) captures one image pixel per CSS pixel or coordinate unit, [Device](/api/E2E/ScreenshotScale/#E2E_ScreenshotScale_Device) keeps native device pixels without downscaling. Default [Css](/api/E2E/ScreenshotScale/#E2E_ScreenshotScale_Css).

**Value:** `ScreenshotScale?`

<a id="E2E_ScreenshotOptions_Threshold_"></a>
<a id="E2E_ScreenshotOptions_Threshold"></a>

### Threshold


```csharp
public double? Threshold { get; init; }
```


How far one pixel's color may drift and still count as the same, from 0 (exact) to 1. Default `expect.toHaveScreenshot.threshold` of the config, else 0.2.

**Value:** [double?](https://learn.microsoft.com/dotnet/api/system.double)

<a id="E2E_ScreenshotOptions_Timeout_"></a>
<a id="E2E_ScreenshotOptions_Timeout"></a>

### Timeout


```csharp
public TimeSpan? Timeout { get; init; }
```


Assertion budget. Defaults to the assertion timeout. Zero sets no deadline of its own: the test timeout bounds it. A negative value is `INVALID_ARGUMENT`.

**Value:** [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan)
