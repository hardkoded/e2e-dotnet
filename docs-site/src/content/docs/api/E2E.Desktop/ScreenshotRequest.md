---
title: "ScreenshotRequest"
description: "The options of ScreenshotAsync(ScreenshotRequest)."
editUrl: false
prev: false
next: false
sidebar:
  label: "ScreenshotRequest"
  hidden: true
---

<a id="E2E_Desktop_ScreenshotRequest"></a>

Namespace: [E2E.Desktop](/api/E2E.Desktop/)


```csharp
public sealed record ScreenshotRequest : IEquatable<ScreenshotRequest>
```


The options of [ScreenshotAsync(ScreenshotRequest)](/api/E2E.Desktop/IDesktopDriver/#E2E_Desktop_IDesktopDriver_ScreenshotAsync_E2E_Desktop_ScreenshotRequest_).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;ScreenshotRequest&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/DesktopDriver.cs)

## Constructors

<a id="E2E_Desktop_ScreenshotRequest__ctor_"></a>
<a id="E2E_Desktop_ScreenshotRequest__ctor_System_String_System_String_System_Int32_"></a>

### ScreenshotRequest(string, string, int)


```csharp
public ScreenshotRequest(string WindowId, string Path, int TimeoutMs)
```


The options of [ScreenshotAsync(ScreenshotRequest)](/api/E2E.Desktop/IDesktopDriver/#E2E_Desktop_IDesktopDriver_ScreenshotAsync_E2E_Desktop_ScreenshotRequest_).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `WindowId` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `Path` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `TimeoutMs` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |

## Properties

<a id="E2E_Desktop_ScreenshotRequest_Path_"></a>
<a id="E2E_Desktop_ScreenshotRequest_Path"></a>

### Path


```csharp
public string Path { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Desktop_ScreenshotRequest_TimeoutMs_"></a>
<a id="E2E_Desktop_ScreenshotRequest_TimeoutMs"></a>

### TimeoutMs


```csharp
public int TimeoutMs { get; init; }
```


**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Desktop_ScreenshotRequest_WindowId_"></a>
<a id="E2E_Desktop_ScreenshotRequest_WindowId"></a>

### WindowId


```csharp
public string WindowId { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
