---
title: "ViewportSize"
description: "The logical size of the screen, in points."
editUrl: false
prev: false
next: false
sidebar:
  label: "ViewportSize"
  hidden: true
---

<a id="E2E_Mobile_ViewportSize"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public readonly record struct ViewportSize : IEquatable<ViewportSize>
```


The logical size of the screen, in points.

**Implements:** [IEquatable&lt;ViewportSize&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/DeviceSupport.cs)

## Constructors

<a id="E2E_Mobile_ViewportSize__ctor_"></a>
<a id="E2E_Mobile_ViewportSize__ctor_System_Double_System_Double_"></a>

### ViewportSize(double, double)


```csharp
public ViewportSize(double Width, double Height)
```


The logical size of the screen, in points.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Width` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |
| `Height` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |

## Properties

<a id="E2E_Mobile_ViewportSize_Height_"></a>
<a id="E2E_Mobile_ViewportSize_Height"></a>

### Height


```csharp
public double Height { get; init; }
```


**Value:** [double](https://learn.microsoft.com/dotnet/api/system.double)

<a id="E2E_Mobile_ViewportSize_Width_"></a>
<a id="E2E_Mobile_ViewportSize_Width"></a>

### Width


```csharp
public double Width { get; init; }
```


**Value:** [double](https://learn.microsoft.com/dotnet/api/system.double)
