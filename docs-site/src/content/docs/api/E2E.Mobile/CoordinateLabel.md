---
title: "CoordinateLabel"
description: "The unit agent-device labels a capture's geometry with on Android: dp with the display density it divided by, or px when it read none. Upstream's coordinates..."
editUrl: false
prev: false
next: false
sidebar:
  label: "CoordinateLabel"
  hidden: true
---

<a id="E2E_Mobile_CoordinateLabel"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public sealed record CoordinateLabel : IEquatable<CoordinateLabel>
```


The unit agent-device labels a capture's geometry with on Android: `dp` with the display density it divided by, or `px` when it read
none. Upstream's `coordinates` of `CaptureSnapshotResult` and `CaptureScreenshotResult`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;CoordinateLabel&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/DeviceSupport.cs)

## Constructors

<a id="E2E_Mobile_CoordinateLabel__ctor_"></a>
<a id="E2E_Mobile_CoordinateLabel__ctor_System_String_System_Nullable_System_Double__"></a>

### CoordinateLabel(string, double?)


```csharp
public CoordinateLabel(string Unit, double? PixelDensity = null)
```


The unit agent-device labels a capture's geometry with on Android: `dp` with the display density it divided by, or `px` when it read
none. Upstream's `coordinates` of `CaptureSnapshotResult` and `CaptureScreenshotResult`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Unit` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `PixelDensity` | [double?](https://learn.microsoft.com/dotnet/api/system.double) |  |

## Properties

<a id="E2E_Mobile_CoordinateLabel_PixelDensity_"></a>
<a id="E2E_Mobile_CoordinateLabel_PixelDensity"></a>

### PixelDensity


```csharp
public double? PixelDensity { get; init; }
```


**Value:** [double?](https://learn.microsoft.com/dotnet/api/system.double)

<a id="E2E_Mobile_CoordinateLabel_Unit_"></a>
<a id="E2E_Mobile_CoordinateLabel_Unit"></a>

### Unit


```csharp
public string Unit { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
