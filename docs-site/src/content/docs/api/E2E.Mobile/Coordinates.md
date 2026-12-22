---
title: "Coordinates"
description: "A simulated location."
editUrl: false
prev: false
next: false
sidebar:
  label: "Coordinates"
  hidden: true
---

<a id="E2E_Mobile_Coordinates"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public readonly record struct Coordinates : IEquatable<Coordinates>
```


A simulated location.

**Implements:** [IEquatable&lt;Coordinates&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/Device.cs)

## Constructors

<a id="E2E_Mobile_Coordinates__ctor_"></a>
<a id="E2E_Mobile_Coordinates__ctor_System_Double_System_Double_"></a>

### Coordinates(double, double)


```csharp
public Coordinates(double Latitude, double Longitude)
```


A simulated location.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Latitude` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |
| `Longitude` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |

## Properties

<a id="E2E_Mobile_Coordinates_Latitude_"></a>
<a id="E2E_Mobile_Coordinates_Latitude"></a>

### Latitude


```csharp
public double Latitude { get; init; }
```


**Value:** [double](https://learn.microsoft.com/dotnet/api/system.double)

<a id="E2E_Mobile_Coordinates_Longitude_"></a>
<a id="E2E_Mobile_Coordinates_Longitude"></a>

### Longitude


```csharp
public double Longitude { get; init; }
```


**Value:** [double](https://learn.microsoft.com/dotnet/api/system.double)
