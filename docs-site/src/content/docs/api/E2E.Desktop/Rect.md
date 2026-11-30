---
title: "Rect"
description: "A rectangle in screen points, as the driver reports bounds. Port of upstream's Rect in nodes.ts."
editUrl: false
prev: false
next: false
sidebar:
  label: "Rect"
  hidden: true
---

<a id="E2E_Desktop_Rect"></a>

Namespace: [E2E.Desktop](/api/E2E.Desktop/)


```csharp
public readonly record struct Rect : IEquatable<Rect>
```


A rectangle in screen points, as the driver reports bounds. Port of upstream's `Rect` in `nodes.ts`.

**Implements:** [IEquatable&lt;Rect&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/DesktopDriver.cs)

## Constructors

<a id="E2E_Desktop_Rect__ctor_"></a>
<a id="E2E_Desktop_Rect__ctor_System_Double_System_Double_System_Double_System_Double_"></a>

### Rect(double, double, double, double)


```csharp
public Rect(double X, double Y, double Width, double Height)
```


A rectangle in screen points, as the driver reports bounds. Port of upstream's `Rect` in `nodes.ts`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `X` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |
| `Y` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |
| `Width` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |
| `Height` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |

## Properties

<a id="E2E_Desktop_Rect_Height_"></a>
<a id="E2E_Desktop_Rect_Height"></a>

### Height


```csharp
public double Height { get; init; }
```


**Value:** [double](https://learn.microsoft.com/dotnet/api/system.double)

<a id="E2E_Desktop_Rect_Width_"></a>
<a id="E2E_Desktop_Rect_Width"></a>

### Width


```csharp
public double Width { get; init; }
```


**Value:** [double](https://learn.microsoft.com/dotnet/api/system.double)

<a id="E2E_Desktop_Rect_X_"></a>
<a id="E2E_Desktop_Rect_X"></a>

### X


```csharp
public double X { get; init; }
```


**Value:** [double](https://learn.microsoft.com/dotnet/api/system.double)

<a id="E2E_Desktop_Rect_Y_"></a>
<a id="E2E_Desktop_Rect_Y"></a>

### Y


```csharp
public double Y { get; init; }
```


**Value:** [double](https://learn.microsoft.com/dotnet/api/system.double)
