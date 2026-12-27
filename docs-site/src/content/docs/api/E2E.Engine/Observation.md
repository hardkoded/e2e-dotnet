---
title: "Observation"
description: "A redacted semantic snapshot of the current screen."
editUrl: false
prev: false
next: false
sidebar:
  label: "Observation"
  hidden: true
---

<a id="E2E_Engine_Observation"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed class Observation
```


A redacted semantic snapshot of the current screen.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/Observation.cs)

## Properties

<a id="E2E_Engine_Observation_KeyboardVisible_"></a>
<a id="E2E_Engine_Observation_KeyboardVisible"></a>

### KeyboardVisible


```csharp
public bool? KeyboardVisible { get; init; }
```


Whether an on-screen keyboard is showing. Visible keys or dock buttons in the tree can establish true. Set false only
when the platform confirms the keyboard is absent. Null when unknown.

**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Engine_Observation_Location_"></a>
<a id="E2E_Engine_Observation_Location"></a>

### Location


```csharp
public string? Location { get; init; }
```


Where the surface was when captured (upstream's `location`): the page's address on the web. Null on a platform with no
location. [Route](#E2E_Engine_Observation_Route) is the same address without its origin (.NET-only; upstream derives that path from this).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_Observation_MaskedRegionCount_"></a>
<a id="E2E_Engine_Observation_MaskedRegionCount"></a>

### MaskedRegionCount


```csharp
public int? MaskedRegionCount { get; init; }
```


How many regions the engine masked when it took pixels and withheld them itself, or answered a pixels request with a count and no image
(upstream's `maskedRegionCount` of an `EngineSnapshot` without `pixels`), such as a screen with a secure field it could not
bound. The session reads it against the secure nodes and marks [PixelsWithheld](#E2E_Engine_Observation_PixelsWithheld). Null when the image came with its own count
([MaskedRegionCount](/api/E2E.Engine/EngineScreenshot/#E2E_Engine_EngineScreenshot_MaskedRegionCount)), or none was taken.

**Value:** [int?](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Engine_Observation_Pixels_"></a>
<a id="E2E_Engine_Observation_Pixels"></a>

### Pixels


```csharp
public EngineScreenshot? Pixels { get; init; }
```


The screen's pixels, with every secure field covered, when [Pixels](/api/E2E.Engine/ObserveOptions/#E2E_Engine_ObserveOptions_Pixels) asked for them and the engine could
take them (upstream's `EngineSnapshot.pixels` and `maskedRegionCount`, as [EngineScreenshot](/api/E2E.Engine/EngineScreenshot/)). Null when it did
not ask, or when the image could not be taken or proven redacted: the observation is then the tree alone.

**Value:** [EngineScreenshot](/api/E2E.Engine/EngineScreenshot/)

<a id="E2E_Engine_Observation_PixelsWithheld_"></a>
<a id="E2E_Engine_Observation_PixelsWithheld"></a>

### PixelsWithheld


```csharp
public PixelsWithheld? PixelsWithheld { get; init; }
```


Why pixels the engine answered a pixels request with are not in [Pixels](#E2E_Engine_Observation_Pixels) (upstream's `pixelsWithheld`): the session
decides it once, when its masked regions are fewer than the secure nodes. Null when nothing was withheld, and for a screen with no
tree, whose pixels rest on the engine's own proof.

**Value:** `PixelsWithheld?`

<a id="E2E_Engine_Observation_Revision_"></a>
<a id="E2E_Engine_Observation_Revision"></a>

### Revision


```csharp
public string Revision { get; }
```


Which capture of the attempt this is (upstream's `revision`: `b1`, `b2`, and so on). The harness stamps it, not the
engine, as the observation reaches the attempt's agent; it reads empty before then. A step's report names the revision of the
screen it last read.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_Observation_Roots_"></a>
<a id="E2E_Engine_Observation_Roots"></a>

### Roots


```csharp
public required IReadOnlyList<SemanticNode> Roots { get; init; }
```


**Value:** [IReadOnlyList&lt;SemanticNode&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Engine_Observation_Route_"></a>
<a id="E2E_Engine_Observation_Route"></a>

### Route


```csharp
public required string Route { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_Observation_SecureNodeCount_"></a>
<a id="E2E_Engine_Observation_SecureNodeCount"></a>

### SecureNodeCount


```csharp
public int? SecureNodeCount { get; init; }
```


How many secure nodes the engine saw (upstream's `redaction.secureNodeCount`), which [MaskedRegionCount](/api/E2E.Engine/EngineScreenshot/#E2E_Engine_EngineScreenshot_MaskedRegionCount) of
[Pixels](#E2E_Engine_Observation_Pixels) must cover for the image to be proven redacted. A pixel-only observation ([TreeUnavailable](#E2E_Engine_Observation_TreeUnavailable)) has no
tree to count, so the engine reports it. Null when the engine does not: the secure nodes of [Roots](#E2E_Engine_Observation_Roots) are counted instead.

**Value:** [int?](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Engine_Observation_Tabs_"></a>
<a id="E2E_Engine_Observation_Tabs"></a>

### Tabs


```csharp
public EngineTabs? Tabs { get; init; }
```


The tabs the surface has open, when it has more than one (upstream's `EngineSnapshot.tabs`), such as a browser with a tab the app
opened: how many, and the zero-based place, in the order the tabs opened, of the one this observation reads. Null with one tab. The
agent switches between the tabs with `SwitchTabAsync` and closes
them with `CloseTabAsync`.

**Value:** [EngineTabs](/api/E2E.Engine/EngineTabs/)

<a id="E2E_Engine_Observation_TreeUnavailable_"></a>
<a id="E2E_Engine_Observation_TreeUnavailable"></a>

### TreeUnavailable


```csharp
public bool TreeUnavailable { get; init; }
```


The engine read no semantic tree, and [Pixels](#E2E_Engine_Observation_Pixels) are the only evidence of the screen (upstream's `kind: 'pixels'`
observation, which an engine answers when [PixelFallback](/api/E2E.Engine/ObserveOptions/#E2E_Engine_ObserveOptions_PixelFallback) allows it). [Roots](#E2E_Engine_Observation_Roots) is empty then,
the node refs of earlier observations name nothing, and a step that saw such a screen records no replay.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Engine_Observation_Truncated_"></a>
<a id="E2E_Engine_Observation_Truncated"></a>

### Truncated


```csharp
public bool Truncated { get; init; }
```


True when the engine left nodes out to stay within its node budget. Scrolling brings them in.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Engine_Observation_Viewport_"></a>
<a id="E2E_Engine_Observation_Viewport"></a>

### Viewport


```csharp
public TraceViewport? Viewport { get; init; }
```


Upstream's `ObservedScreen.viewport`: the viewport the capture was taken in. Null when the engine did not measure it: the
web engine does, and a scroll on a list then records the share of it the list covered.

**Value:** [TraceViewport](/api/E2E.Engine/TraceViewport/)
