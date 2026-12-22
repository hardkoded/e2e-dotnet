---
title: "RawScreenshotResult"
description: "The screenshot fields a viewport probe and masking read off the device client's response."
editUrl: false
prev: false
next: false
sidebar:
  label: "RawScreenshotResult"
  hidden: true
---

<a id="E2E_Mobile_RawScreenshotResult"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public sealed record RawScreenshotResult : IEquatable<RawScreenshotResult>
```


The screenshot fields a viewport probe and masking read off the device client's response.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;RawScreenshotResult&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/DeviceSupport.cs)

## Properties

<a id="E2E_Mobile_RawScreenshotResult_Coordinates_"></a>
<a id="E2E_Mobile_RawScreenshotResult_Coordinates"></a>

### Coordinates


```csharp
public CoordinateLabel? Coordinates { get; init; }
```


The unit of the capture's geometry, when agent-device labels it (Android under dp).

**Value:** [CoordinateLabel](/api/E2E.Mobile/CoordinateLabel/)

<a id="E2E_Mobile_RawScreenshotResult_Height_"></a>
<a id="E2E_Mobile_RawScreenshotResult_Height"></a>

### Height


```csharp
public double? Height { get; init; }
```


**Value:** [double?](https://learn.microsoft.com/dotnet/api/system.double)

<a id="E2E_Mobile_RawScreenshotResult_LogicalHeight_"></a>
<a id="E2E_Mobile_RawScreenshotResult_LogicalHeight"></a>

### LogicalHeight


```csharp
public double? LogicalHeight { get; init; }
```


**Value:** [double?](https://learn.microsoft.com/dotnet/api/system.double)

<a id="E2E_Mobile_RawScreenshotResult_LogicalWidth_"></a>
<a id="E2E_Mobile_RawScreenshotResult_LogicalWidth"></a>

### LogicalWidth


```csharp
public double? LogicalWidth { get; init; }
```


**Value:** [double?](https://learn.microsoft.com/dotnet/api/system.double)

<a id="E2E_Mobile_RawScreenshotResult_Path_"></a>
<a id="E2E_Mobile_RawScreenshotResult_Path"></a>

### Path


```csharp
public string? Path { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_RawScreenshotResult_PixelDensity_"></a>
<a id="E2E_Mobile_RawScreenshotResult_PixelDensity"></a>

### PixelDensity


```csharp
public double? PixelDensity { get; init; }
```


**Value:** [double?](https://learn.microsoft.com/dotnet/api/system.double)

<a id="E2E_Mobile_RawScreenshotResult_Width_"></a>
<a id="E2E_Mobile_RawScreenshotResult_Width"></a>

### Width


```csharp
public double? Width { get; init; }
```


**Value:** [double?](https://learn.microsoft.com/dotnet/api/system.double)
