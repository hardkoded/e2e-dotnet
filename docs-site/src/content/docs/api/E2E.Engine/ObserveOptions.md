---
title: "ObserveOptions"
description: "What an observation takes besides the tree. Upstream's EngineObserveOptions."
editUrl: false
prev: false
next: false
sidebar:
  label: "ObserveOptions"
  hidden: true
---

<a id="E2E_Engine_ObserveOptions"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record ObserveOptions : IEquatable<ObserveOptions>
```


What an observation takes besides the tree. Upstream's `EngineObserveOptions`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;ObserveOptions&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/Observation.cs)

## Properties

<a id="E2E_Engine_ObserveOptions_Comparable_"></a>
<a id="E2E_Engine_ObserveOptions_Comparable"></a>

### Comparable


```csharp
public bool Comparable { get; init; }
```


Take the pixels in a state fit for comparing against a stored one: the status bar normalized.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Engine_ObserveOptions_FullPage_"></a>
<a id="E2E_Engine_ObserveOptions_FullPage"></a>

### FullPage


```csharp
public bool FullPage { get; init; }
```


With [Pixels](#E2E_Engine_ObserveOptions_Pixels), the whole scrollable page rather than the viewport, with [Scroll](/api/E2E.Engine/EngineScreenshot/#E2E_Engine_EngineScreenshot_Scroll) set to where the
viewport sits in it. The engine masks every secure field on the page and counts them all in
[MaskedRegionCount](/api/E2E.Engine/Observation/#E2E_Engine_Observation_MaskedRegionCount): the harness checks the count against the tree's secure nodes, so a tree read only to the
viewport proves nothing below it. An engine that cannot capture beyond the viewport throws `UNSUPPORTED_CAPABILITY`.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Engine_ObserveOptions_PixelFallback_"></a>
<a id="E2E_Engine_ObserveOptions_PixelFallback"></a>

### PixelFallback


```csharp
public bool PixelFallback { get; init; }
```


Let the engine answer a screen whose semantic tree it could not read with a pixel-only observation
([TreeUnavailable](/api/E2E.Engine/Observation/#E2E_Engine_Observation_TreeUnavailable)) instead of an error. The agent asks; a locator or an assertion does not.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Engine_ObserveOptions_Pixels_"></a>
<a id="E2E_Engine_ObserveOptions_Pixels"></a>

### Pixels


```csharp
public bool Pixels { get; init; }
```


Take the screen's pixels with the tree ([Pixels](/api/E2E.Engine/Observation/#E2E_Engine_Observation_Pixels)).

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Engine_ObserveOptions_Scale_"></a>
<a id="E2E_Engine_ObserveOptions_Scale"></a>

### Scale


```csharp
public ScreenshotScale? Scale { get; init; }
```


With [Pixels](#E2E_Engine_ObserveOptions_Pixels), the preferred pixel density to capture at: [Css](/api/E2E/ScreenshotScale/#E2E_ScreenshotScale_Css) (default) for one image pixel
per logical pixel, or [Device](/api/E2E/ScreenshotScale/#E2E_ScreenshotScale_Device) for native device pixels. Engines that always capture at native density
(such as mobile or desktop) may ignore this preference and report the actual ratio via [Scale](/api/E2E.Engine/EngineScreenshot/#E2E_Engine_EngineScreenshot_Scale).

**Value:** `ScreenshotScale?`
