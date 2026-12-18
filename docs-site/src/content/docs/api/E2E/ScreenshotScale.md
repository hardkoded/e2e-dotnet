---
title: "ScreenshotScale"
description: "Pixel density of a ToHaveScreenshotAsync capture: Css for one image pixel per CSS pixel or coordinate unit, Device for native device pixels."
editUrl: false
prev: false
next: false
sidebar:
  label: "ScreenshotScale"
  hidden: true
---

<a id="E2E_ScreenshotScale"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public enum ScreenshotScale
```


Pixel density of a `ToHaveScreenshotAsync` capture: [Css](#E2E_ScreenshotScale_Css) for one image pixel per CSS pixel or coordinate unit, [Device](#E2E_ScreenshotScale_Device) for native device pixels.

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Expect/ScreenshotOptions.cs)

## Fields

<a id="E2E_ScreenshotScale_Css"></a>

### Css


```csharp
Css = 0
```


One image pixel per CSS pixel or coordinate unit.

**Value:** [ScreenshotScale](./)

<a id="E2E_ScreenshotScale_Device"></a>

### Device


```csharp
Device = 1
```


Native device pixels, without downscaling.

**Value:** [ScreenshotScale](./)
