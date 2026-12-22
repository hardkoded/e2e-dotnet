---
title: "ScreenshotMasking"
description: "Screenshot masking policy; PNG parsing and encoding belong to ImageOps."
editUrl: false
prev: false
next: false
sidebar:
  label: "ScreenshotMasking"
  hidden: true
---

<a id="E2E_Mobile_ScreenshotMasking"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public static class ScreenshotMasking
```


Screenshot masking policy; PNG parsing and encoding belong to `ImageOps`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/ScreenshotMasking.cs)

## Methods

<a id="E2E_Mobile_ScreenshotMasking_MaskPng_"></a>
<a id="E2E_Mobile_ScreenshotMasking_MaskPng_System_Byte___System_Collections_Generic_IReadOnlyList_E2E_Mobile_Rect__E2E_Mobile_PointScale_"></a>

### `MaskPng(byte[], IReadOnlyList<Rect>, PointScale?)`


```csharp
public static byte[]? MaskPng(byte[] bytes, IReadOnlyList<Rect> rects, PointScale? scale = null)
```


Paints each requested rectangle opaque black, rounding outward and clipping to the image. The rectangles are in logical points; the
image may be at device scale, so they are scaled by its width over [PointWidth](/api/E2E.Mobile/PointScale.ByWidth/#E2E_Mobile_PointScale_ByWidth_PointWidth), and without a positive
one they are in image pixels. At a [PointScale.ByDensity](/api/E2E.Mobile/PointScale.ByDensity/) the image must be the screen's width in whole pixels and at
least its height, else the result is null (upstream's `'size-mismatch'`): the width proves the image is at that density, with the
screen at its top left, which the placement takes for granted. Rows below the screen are a system bar the window leaves out.
Rectangles in the [PointScale.Physical](/api/E2E.Mobile/PointScale.Physical/) screen's pixels are already the image's, wherever a system bar puts the screen in it,
and an image smaller than that screen is null. An image that is portrait where the [PointWidth](/api/E2E.Mobile/PointScale.ByWidth/#E2E_Mobile_PointScale_ByWidth_PointWidth) by
[PointHeight](/api/E2E.Mobile/PointScale.ByWidth/#E2E_Mobile_PointScale_ByWidth_PointHeight) screen is landscape, or the reverse, is that screen turned 90 degrees, as an iOS simulator's
capture can be in landscape. Nothing says which way, so each rectangle is painted where either turn puts it. Returns `bytes`
itself when there is nothing to mask. Throws [InvalidDataException](https://learn.microsoft.com/dotnet/api/system.io.invaliddataexception) when the bytes are not a whole PNG.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `bytes` | [byte\[\]](https://learn.microsoft.com/dotnet/api/system.byte) |  |
| `rects` | [IReadOnlyList&lt;Rect&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1) |  |
| `scale` | [PointScale](/api/E2E.Mobile/PointScale/) |  |

**Returns:** [byte\[\]](https://learn.microsoft.com/dotnet/api/system.byte)
