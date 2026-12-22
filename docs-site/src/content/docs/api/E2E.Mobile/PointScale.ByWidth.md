---
title: "PointScale.ByWidth"
description: "The image's width over PointWidth; without a positive one, the rectangles are in image pixels. An image turned 90 degrees from the PointWidth by PointHeight..."
editUrl: false
prev: false
next: false
sidebar:
  label: "PointScale.ByWidth"
  hidden: true
---

<a id="E2E_Mobile_PointScale_ByWidth"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public sealed record PointScale.ByWidth : PointScale, IEquatable<PointScale>, IEquatable<PointScale.ByWidth>
```


The image's width over `PointWidth`; without a positive one, the rectangles are in image pixels. An image turned 90 degrees from the `PointWidth` by `PointHeight` screen is masked at both turns.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [PointScale](/api/E2E.Mobile/PointScale/)

**Implements:** [IEquatable&lt;PointScale&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [IEquatable&lt;PointScale.ByWidth&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/ScreenshotMasking.cs)

## Constructors

<a id="E2E_Mobile_PointScale_ByWidth__ctor_"></a>
<a id="E2E_Mobile_PointScale_ByWidth__ctor_System_Nullable_System_Double__System_Nullable_System_Double__"></a>

### ByWidth(double?, double?)


```csharp
public ByWidth(double? PointWidth = null, double? PointHeight = null)
```


The image's width over `PointWidth`; without a positive one, the rectangles are in image pixels. An image turned 90 degrees from the `PointWidth` by `PointHeight` screen is masked at both turns.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `PointWidth` | [double?](https://learn.microsoft.com/dotnet/api/system.double) |  |
| `PointHeight` | [double?](https://learn.microsoft.com/dotnet/api/system.double) |  |

## Properties

<a id="E2E_Mobile_PointScale_ByWidth_PointHeight_"></a>
<a id="E2E_Mobile_PointScale_ByWidth_PointHeight"></a>

### PointHeight


```csharp
public double? PointHeight { get; init; }
```


**Value:** [double?](https://learn.microsoft.com/dotnet/api/system.double)

<a id="E2E_Mobile_PointScale_ByWidth_PointWidth_"></a>
<a id="E2E_Mobile_PointScale_ByWidth_PointWidth"></a>

### PointWidth


```csharp
public double? PointWidth { get; init; }
```


**Value:** [double?](https://learn.microsoft.com/dotnet/api/system.double)
