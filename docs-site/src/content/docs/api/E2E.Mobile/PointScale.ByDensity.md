---
title: "PointScale.ByDensity"
description: "The image is Screen at Density, with the screen at its top left."
editUrl: false
prev: false
next: false
sidebar:
  label: "PointScale.ByDensity"
  hidden: true
---

<a id="E2E_Mobile_PointScale_ByDensity"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public sealed record PointScale.ByDensity : PointScale, IEquatable<PointScale>, IEquatable<PointScale.ByDensity>
```


The image is `Screen` at `Density`, with the screen at its top left.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [PointScale](/api/E2E.Mobile/PointScale/)

**Implements:** [IEquatable&lt;PointScale&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [IEquatable&lt;PointScale.ByDensity&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/ScreenshotMasking.cs)

## Constructors

<a id="E2E_Mobile_PointScale_ByDensity__ctor_"></a>
<a id="E2E_Mobile_PointScale_ByDensity__ctor_System_Double_System_Nullable_E2E_Mobile_ViewportSize__"></a>

### ByDensity(double, ViewportSize?)


```csharp
public ByDensity(double Density, ViewportSize? Screen)
```


The image is `Screen` at `Density`, with the screen at its top left.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Density` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |
| `Screen` | `ViewportSize?` |  |

## Properties

<a id="E2E_Mobile_PointScale_ByDensity_Density_"></a>
<a id="E2E_Mobile_PointScale_ByDensity_Density"></a>

### Density


```csharp
public double Density { get; init; }
```


**Value:** [double](https://learn.microsoft.com/dotnet/api/system.double)

<a id="E2E_Mobile_PointScale_ByDensity_Screen_"></a>
<a id="E2E_Mobile_PointScale_ByDensity_Screen"></a>

### Screen


```csharp
public ViewportSize? Screen { get; init; }
```


**Value:** `ViewportSize?`
