---
title: "AppScreenshotOptions"
description: "The part of the screen Screen.ScreenshotAsync takes. Upstream's AppScreenshotOptions."
editUrl: false
prev: false
next: false
sidebar:
  label: "AppScreenshotOptions"
  hidden: true
---

<a id="E2E_AppScreenshotOptions"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed class AppScreenshotOptions
```


The part of the screen `Screen.ScreenshotAsync` takes. Upstream's `AppScreenshotOptions`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Expect/ScreenshotOptions.cs)

## Properties

<a id="E2E_AppScreenshotOptions_Clip_"></a>
<a id="E2E_AppScreenshotOptions_Clip"></a>

### Clip


```csharp
public ScreenshotClip? Clip { get; init; }
```


Only this rectangle, measured from the viewport's top-left corner, or from the page's with [FullPage](#E2E_AppScreenshotOptions_FullPage). The part outside the
screenshot is left out. Without [FullPage](#E2E_AppScreenshotOptions_FullPage), one with nothing of the viewport inside it fails with `INVALID_ARGUMENT`.
With [FullPage](#E2E_AppScreenshotOptions_FullPage), one past the end of the page fails the same way in `ScreenshotAsync`, while
`ToHaveScreenshotAsync` waits for the page to grow to it.

**Value:** [ScreenshotClip](/api/E2E/ScreenshotClip/)

<a id="E2E_AppScreenshotOptions_FullPage_"></a>
<a id="E2E_AppScreenshotOptions_FullPage"></a>

### FullPage


```csharp
public bool? FullPage { get; init; }
```


The whole scrollable page rather than the viewport. An engine that cannot capture beyond the viewport, such as the mobile
and desktop engines, fails with `UNSUPPORTED_CAPABILITY`.

**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)
