---
title: "Drag"
description: "One finger drag in logical pixels for agent-device's pan, with a start point and travel delta. Upstream's Drag."
editUrl: false
prev: false
next: false
sidebar:
  label: "Drag"
  hidden: true
---

<a id="E2E_Mobile_Drag"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public readonly record struct Drag : IEquatable<Drag>
```


One finger drag in logical pixels for agent-device's `pan`, with a start point and travel delta. Upstream's `Drag`.

**Implements:** [IEquatable&lt;Drag&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/DeviceSupport.cs)

## Constructors

<a id="E2E_Mobile_Drag__ctor_"></a>
<a id="E2E_Mobile_Drag__ctor_System_Double_System_Double_System_Double_System_Double_"></a>

### Drag(double, double, double, double)


```csharp
public Drag(double X, double Y, double Dx, double Dy)
```


One finger drag in logical pixels for agent-device's `pan`, with a start point and travel delta. Upstream's `Drag`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `X` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |
| `Y` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |
| `Dx` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |
| `Dy` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |

## Properties

<a id="E2E_Mobile_Drag_Dx_"></a>
<a id="E2E_Mobile_Drag_Dx"></a>

### Dx


```csharp
public double Dx { get; init; }
```


**Value:** [double](https://learn.microsoft.com/dotnet/api/system.double)

<a id="E2E_Mobile_Drag_Dy_"></a>
<a id="E2E_Mobile_Drag_Dy"></a>

### Dy


```csharp
public double Dy { get; init; }
```


**Value:** [double](https://learn.microsoft.com/dotnet/api/system.double)

<a id="E2E_Mobile_Drag_X_"></a>
<a id="E2E_Mobile_Drag_X"></a>

### X


```csharp
public double X { get; init; }
```


**Value:** [double](https://learn.microsoft.com/dotnet/api/system.double)

<a id="E2E_Mobile_Drag_Y_"></a>
<a id="E2E_Mobile_Drag_Y"></a>

### Y


```csharp
public double Y { get; init; }
```


**Value:** [double](https://learn.microsoft.com/dotnet/api/system.double)
