---
title: "ScrollBox"
description: "A scroll container's box, and whether agent-device reports content hidden above or below it. Upstream's ScrollBox."
editUrl: false
prev: false
next: false
sidebar:
  label: "ScrollBox"
  hidden: true
---

<a id="E2E_Mobile_ScrollBox"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public readonly record struct ScrollBox : IEquatable<ScrollBox>
```


A scroll container's box, and whether agent-device reports content hidden above or below it. Upstream's `ScrollBox`.

**Implements:** [IEquatable&lt;ScrollBox&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/DeviceSupport.cs)

## Constructors

<a id="E2E_Mobile_ScrollBox__ctor_"></a>
<a id="E2E_Mobile_ScrollBox__ctor_System_Double_System_Double_System_Double_System_Double_System_Boolean_System_Boolean_"></a>

### ScrollBox(double, double, double, double, bool, bool)


```csharp
public ScrollBox(double X, double Y, double Width, double Height, bool HiddenAbove, bool HiddenBelow)
```


A scroll container's box, and whether agent-device reports content hidden above or below it. Upstream's `ScrollBox`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `X` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |
| `Y` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |
| `Width` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |
| `Height` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |
| `HiddenAbove` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) |  |
| `HiddenBelow` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) |  |

## Properties

<a id="E2E_Mobile_ScrollBox_Height_"></a>
<a id="E2E_Mobile_ScrollBox_Height"></a>

### Height


```csharp
public double Height { get; init; }
```


**Value:** [double](https://learn.microsoft.com/dotnet/api/system.double)

<a id="E2E_Mobile_ScrollBox_HiddenAbove_"></a>
<a id="E2E_Mobile_ScrollBox_HiddenAbove"></a>

### HiddenAbove


```csharp
public bool HiddenAbove { get; init; }
```


**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Mobile_ScrollBox_HiddenBelow_"></a>
<a id="E2E_Mobile_ScrollBox_HiddenBelow"></a>

### HiddenBelow


```csharp
public bool HiddenBelow { get; init; }
```


**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Mobile_ScrollBox_Rect_"></a>
<a id="E2E_Mobile_ScrollBox_Rect"></a>

### Rect


```csharp
public Rect Rect { get; }
```


**Value:** [Rect](/api/E2E.Mobile/Rect/)

<a id="E2E_Mobile_ScrollBox_Width_"></a>
<a id="E2E_Mobile_ScrollBox_Width"></a>

### Width


```csharp
public double Width { get; init; }
```


**Value:** [double](https://learn.microsoft.com/dotnet/api/system.double)

<a id="E2E_Mobile_ScrollBox_X_"></a>
<a id="E2E_Mobile_ScrollBox_X"></a>

### X


```csharp
public double X { get; init; }
```


**Value:** [double](https://learn.microsoft.com/dotnet/api/system.double)

<a id="E2E_Mobile_ScrollBox_Y_"></a>
<a id="E2E_Mobile_ScrollBox_Y"></a>

### Y


```csharp
public double Y { get; init; }
```


**Value:** [double](https://learn.microsoft.com/dotnet/api/system.double)
