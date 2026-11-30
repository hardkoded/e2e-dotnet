---
title: "ScreenshotResult"
description: "What ScreenshotAsync(ScreenshotRequest) answers."
editUrl: false
prev: false
next: false
sidebar:
  label: "ScreenshotResult"
  hidden: true
---

<a id="E2E_Desktop_ScreenshotResult"></a>

Namespace: [E2E.Desktop](/api/E2E.Desktop/)


```csharp
public sealed record ScreenshotResult : IEquatable<ScreenshotResult>
```


What [ScreenshotAsync(ScreenshotRequest)](/api/E2E.Desktop/IDesktopDriver/#E2E_Desktop_IDesktopDriver_ScreenshotAsync_E2E_Desktop_ScreenshotRequest_) answers.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;ScreenshotResult&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/DesktopDriver.cs)

## Constructors

<a id="E2E_Desktop_ScreenshotResult__ctor_"></a>
<a id="E2E_Desktop_ScreenshotResult__ctor_System_Nullable_System_Double__"></a>

### ScreenshotResult(double?)


```csharp
public ScreenshotResult(double? ScaleFactor)
```


What [ScreenshotAsync(ScreenshotRequest)](/api/E2E.Desktop/IDesktopDriver/#E2E_Desktop_IDesktopDriver_ScreenshotAsync_E2E_Desktop_ScreenshotRequest_) answers.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `ScaleFactor` | [double?](https://learn.microsoft.com/dotnet/api/system.double) |  |

## Properties

<a id="E2E_Desktop_ScreenshotResult_ScaleFactor_"></a>
<a id="E2E_Desktop_ScreenshotResult_ScaleFactor"></a>

### ScaleFactor


```csharp
public double? ScaleFactor { get; init; }
```


**Value:** [double?](https://learn.microsoft.com/dotnet/api/system.double)
