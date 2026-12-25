---
title: "ScreenScreenshotOptions"
description: "Options of Expect.That(screen).ToHaveScreenshotAsync: those of a locator's (ScreenshotOptions, which converts to this type), and the part of the screen Scree..."
editUrl: false
prev: false
next: false
sidebar:
  label: "ScreenScreenshotOptions"
  hidden: true
---

<a id="E2E_ScreenScreenshotOptions"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed class ScreenScreenshotOptions
```


Options of `Expect.That(screen).ToHaveScreenshotAsync`: those of a locator's ([ScreenshotOptions](/api/E2E/ScreenshotOptions/), which converts to this
type), and the part of the screen `Screen.ScreenshotAsync` takes. Upstream's `ScreenScreenshotOptions`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Expect/ScreenshotOptions.cs)

## Properties

<a id="E2E_ScreenScreenshotOptions_Clip_"></a>
<a id="E2E_ScreenScreenshotOptions_Clip"></a>

### Clip


```csharp
public ScreenshotClip? Clip { get; init; }
```


Only this rectangle, measured from the viewport's top-left corner, or from the page's with [FullPage](/api/E2E/AppScreenshotOptions/#E2E_AppScreenshotOptions_FullPage). The part outside the
screenshot is left out. Without [FullPage](/api/E2E/AppScreenshotOptions/#E2E_AppScreenshotOptions_FullPage), one with nothing of the viewport inside it fails with `INVALID_ARGUMENT`.
With [FullPage](/api/E2E/AppScreenshotOptions/#E2E_AppScreenshotOptions_FullPage), one past the end of the page fails the same way in `ScreenshotAsync`, while
`ToHaveScreenshotAsync` waits for the page to grow to it.

**Value:** [ScreenshotClip](/api/E2E/ScreenshotClip/)

<a id="E2E_ScreenScreenshotOptions_FullPage_"></a>
<a id="E2E_ScreenScreenshotOptions_FullPage"></a>

### FullPage


```csharp
public bool? FullPage { get; init; }
```


The whole scrollable page rather than the viewport. An engine that cannot capture beyond the viewport, such as the mobile
and desktop engines, fails with `UNSUPPORTED_CAPABILITY`.

**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_ScreenScreenshotOptions_Mask_"></a>
<a id="E2E_ScreenScreenshotOptions_Mask"></a>

### Mask


```csharp
public IReadOnlyList<Locator>? Mask { get; init; }
```


Locators painted over before comparing, for content that changes from run to run. On the web and Electron, a hidden match that keeps
its box is painted over too, unless it is inside a frame.

**Value:** [IReadOnlyList&lt;Locator&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_ScreenScreenshotOptions_MaskColor_"></a>
<a id="E2E_ScreenScreenshotOptions_MaskColor"></a>

### MaskColor


```csharp
public string? MaskColor { get; init; }
```


Color of the [Mask](/api/E2E/ScreenshotOptions/#E2E_ScreenshotOptions_Mask) boxes and [MaskRegions](/api/E2E/ScreenshotOptions/#E2E_ScreenshotOptions_MaskRegions), written `#rrggbb`. Default `#ff00ff`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_ScreenScreenshotOptions_MaskRegions_"></a>
<a id="E2E_ScreenScreenshotOptions_MaskRegions"></a>

### MaskRegions


```csharp
public IReadOnlyList<ScreenshotClip>? MaskRegions { get; init; }
```


Rectangles painted over before comparing, for content no locator reaches, such as a part of a canvas. Measured as `Clip` is:
in CSS pixels from the viewport's top-left corner, or the page's with `FullPage`, never from the clip's or the locator's box.
Painted beside [Mask](/api/E2E/ScreenshotOptions/#E2E_ScreenshotOptions_Mask)'s boxes, after the engine masks secure fields; the part outside the screenshot is left out.

**Value:** [IReadOnlyList&lt;ScreenshotClip&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_ScreenScreenshotOptions_MaxDiffPixelRatio_"></a>
<a id="E2E_ScreenScreenshotOptions_MaxDiffPixelRatio"></a>

### MaxDiffPixelRatio


```csharp
public double? MaxDiffPixelRatio { get; init; }
```


What share of the pixels may differ, from 0 to 1. Default 0, or the config's `expect.toHaveScreenshot.maxDiffPixelRatio` when the call sets no [MaxDiffPixels](/api/E2E/ScreenshotOptions/#E2E_ScreenshotOptions_MaxDiffPixels) either. With [MaxDiffPixels](/api/E2E/ScreenshotOptions/#E2E_ScreenshotOptions_MaxDiffPixels) also set, the smaller count wins.

**Value:** [double?](https://learn.microsoft.com/dotnet/api/system.double)

<a id="E2E_ScreenScreenshotOptions_MaxDiffPixels_"></a>
<a id="E2E_ScreenScreenshotOptions_MaxDiffPixels"></a>

### MaxDiffPixels


```csharp
public int? MaxDiffPixels { get; init; }
```


How many pixels may differ. Default 0, or the config's `expect.toHaveScreenshot.maxDiffPixels` when the call sets no [MaxDiffPixelRatio](/api/E2E/ScreenshotOptions/#E2E_ScreenshotOptions_MaxDiffPixelRatio) either.

**Value:** [int?](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_ScreenScreenshotOptions_Scale_"></a>
<a id="E2E_ScreenScreenshotOptions_Scale"></a>

### Scale


```csharp
public ScreenshotScale? Scale { get; init; }
```


Pixel density of the captured image: [Css](/api/E2E/ScreenshotScale/#E2E_ScreenshotScale_Css) captures one image pixel per CSS pixel or coordinate unit, [Device](/api/E2E/ScreenshotScale/#E2E_ScreenshotScale_Device) keeps native device pixels without downscaling. Default [Css](/api/E2E/ScreenshotScale/#E2E_ScreenshotScale_Css).

**Value:** `ScreenshotScale?`

<a id="E2E_ScreenScreenshotOptions_Threshold_"></a>
<a id="E2E_ScreenScreenshotOptions_Threshold"></a>

### Threshold


```csharp
public double? Threshold { get; init; }
```


How far one pixel's color may drift and still count as the same, from 0 (exact) to 1. Default `expect.toHaveScreenshot.threshold` of the config, else 0.2.

**Value:** [double?](https://learn.microsoft.com/dotnet/api/system.double)

<a id="E2E_ScreenScreenshotOptions_Timeout_"></a>
<a id="E2E_ScreenScreenshotOptions_Timeout"></a>

### Timeout


```csharp
public TimeSpan? Timeout { get; init; }
```


Assertion budget. Defaults to the assertion timeout. Zero sets no deadline of its own: the test timeout bounds it. A negative value is `INVALID_ARGUMENT`.

**Value:** [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan)

## Operators

<a id="E2E_ScreenScreenshotOptions_op_Implicit_"></a>
<a id="E2E_ScreenScreenshotOptions_op_Implicit_E2E_ScreenshotOptions__E2E_ScreenScreenshotOptions"></a>

### implicit operator ScreenScreenshotOptions?(ScreenshotOptions?)


```csharp
public static implicit operator ScreenScreenshotOptions?(ScreenshotOptions? options)
```


A locator's options are a screen's without a region.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [ScreenshotOptions](/api/E2E/ScreenshotOptions/) |  |

**Returns:** [ScreenScreenshotOptions](./)
