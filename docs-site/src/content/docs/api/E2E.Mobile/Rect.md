---
title: "Rect"
description: "A box on the screen, in the device's logical points."
editUrl: false
prev: false
next: false
sidebar:
  label: "Rect"
  hidden: true
---

<a id="E2E_Mobile_Rect"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public readonly record struct Rect : IEquatable<Rect>
```


A box on the screen, in the device's logical points.

**Implements:** [IEquatable&lt;Rect&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/DeviceSupport.cs)

## Constructors

<a id="E2E_Mobile_Rect__ctor_"></a>
<a id="E2E_Mobile_Rect__ctor_System_Double_System_Double_System_Double_System_Double_"></a>

### Rect(double, double, double, double)


```csharp
public Rect(double X, double Y, double Width, double Height)
```


A box on the screen, in the device's logical points.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `X` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |
| `Y` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |
| `Width` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |
| `Height` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |

## Properties

<a id="E2E_Mobile_Rect_Height_"></a>
<a id="E2E_Mobile_Rect_Height"></a>

### Height


```csharp
public double Height { get; init; }
```


**Value:** [double](https://learn.microsoft.com/dotnet/api/system.double)

<a id="E2E_Mobile_Rect_Width_"></a>
<a id="E2E_Mobile_Rect_Width"></a>

### Width


```csharp
public double Width { get; init; }
```


**Value:** [double](https://learn.microsoft.com/dotnet/api/system.double)

<a id="E2E_Mobile_Rect_X_"></a>
<a id="E2E_Mobile_Rect_X"></a>

### X


```csharp
public double X { get; init; }
```


**Value:** [double](https://learn.microsoft.com/dotnet/api/system.double)

<a id="E2E_Mobile_Rect_Y_"></a>
<a id="E2E_Mobile_Rect_Y"></a>

### Y


```csharp
public double Y { get; init; }
```


**Value:** [double](https://learn.microsoft.com/dotnet/api/system.double)

## Methods

<a id="E2E_Mobile_Rect_WithHidden_"></a>
<a id="E2E_Mobile_Rect_WithHidden_System_Boolean_System_Boolean_"></a>

### WithHidden(bool, bool)


```csharp
public ScrollBox WithHidden(bool hiddenAbove, bool hiddenBelow)
```


This box with the pair of flags a scroll container carries, as [ScrollBox](/api/E2E.Mobile/ScrollBox/).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `hiddenAbove` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) |  |
| `hiddenBelow` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) |  |

**Returns:** [ScrollBox](/api/E2E.Mobile/ScrollBox/)
