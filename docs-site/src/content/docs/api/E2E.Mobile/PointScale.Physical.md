---
title: "PointScale.Physical"
description: "The rectangles are in the pixels of Screen already, wherever a system bar puts it in the image."
editUrl: false
prev: false
next: false
sidebar:
  label: "PointScale.Physical"
  hidden: true
---

<a id="E2E_Mobile_PointScale_Physical"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public sealed record PointScale.Physical : PointScale, IEquatable<PointScale>, IEquatable<PointScale.Physical>
```


The rectangles are in the pixels of `Screen` already, wherever a system bar puts it in the image.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [PointScale](/api/E2E.Mobile/PointScale/)

**Implements:** [IEquatable&lt;PointScale&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [IEquatable&lt;PointScale.Physical&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/ScreenshotMasking.cs)

## Constructors

<a id="E2E_Mobile_PointScale_Physical__ctor_"></a>
<a id="E2E_Mobile_PointScale_Physical__ctor_System_Nullable_E2E_Mobile_ViewportSize__"></a>

### Physical(ViewportSize?)


```csharp
public Physical(ViewportSize? Screen)
```


The rectangles are in the pixels of `Screen` already, wherever a system bar puts it in the image.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Screen` | `ViewportSize?` |  |

## Properties

<a id="E2E_Mobile_PointScale_Physical_Screen_"></a>
<a id="E2E_Mobile_PointScale_Physical_Screen"></a>

### Screen


```csharp
public ViewportSize? Screen { get; init; }
```


**Value:** `ViewportSize?`
