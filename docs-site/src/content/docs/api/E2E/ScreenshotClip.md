---
title: "ScreenshotClip"
description: "A rectangle of a screenshot, in CSS pixels from its top-left corner: the part Clip keeps, or one of MaskRegions. Upstream's ScreenshotClip."
editUrl: false
prev: false
next: false
sidebar:
  label: "ScreenshotClip"
  hidden: true
---

<a id="E2E_ScreenshotClip"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed record ScreenshotClip : IEquatable<ScreenshotClip>
```


A rectangle of a screenshot, in CSS pixels from its top-left corner: the part `Clip` keeps, or one of `MaskRegions`. Upstream's `ScreenshotClip`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;ScreenshotClip&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Expect/ScreenshotOptions.cs)

## Constructors

<a id="E2E_ScreenshotClip__ctor_"></a>
<a id="E2E_ScreenshotClip__ctor_System_Double_System_Double_System_Double_System_Double_"></a>

### ScreenshotClip(double, double, double, double)


```csharp
public ScreenshotClip(double X, double Y, double Width, double Height)
```


A rectangle of a screenshot, in CSS pixels from its top-left corner: the part `Clip` keeps, or one of `MaskRegions`. Upstream's `ScreenshotClip`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `X` | [double](https://learn.microsoft.com/dotnet/api/system.double) | Distance from the left edge. |
| `Y` | [double](https://learn.microsoft.com/dotnet/api/system.double) | Distance from the top edge. |
| `Width` | [double](https://learn.microsoft.com/dotnet/api/system.double) | Width, above 0. |
| `Height` | [double](https://learn.microsoft.com/dotnet/api/system.double) | Height, above 0. |

## Properties

<a id="E2E_ScreenshotClip_Height_"></a>
<a id="E2E_ScreenshotClip_Height"></a>

### Height


```csharp
public double Height { get; init; }
```


Height, above 0.

**Value:** [double](https://learn.microsoft.com/dotnet/api/system.double)

<a id="E2E_ScreenshotClip_Width_"></a>
<a id="E2E_ScreenshotClip_Width"></a>

### Width


```csharp
public double Width { get; init; }
```


Width, above 0.

**Value:** [double](https://learn.microsoft.com/dotnet/api/system.double)

<a id="E2E_ScreenshotClip_X_"></a>
<a id="E2E_ScreenshotClip_X"></a>

### X


```csharp
public double X { get; init; }
```


Distance from the left edge.

**Value:** [double](https://learn.microsoft.com/dotnet/api/system.double)

<a id="E2E_ScreenshotClip_Y_"></a>
<a id="E2E_ScreenshotClip_Y"></a>

### Y


```csharp
public double Y { get; init; }
```


Distance from the top edge.

**Value:** [double](https://learn.microsoft.com/dotnet/api/system.double)
