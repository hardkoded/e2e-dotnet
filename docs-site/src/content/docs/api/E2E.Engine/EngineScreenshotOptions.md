---
title: "EngineScreenshotOptions"
description: "What ScreenshotArtifactAsync captures when it is not the viewport. Upstream's EngineScreenshotOptions: fullPage is always true there, so an instance of this..."
editUrl: false
prev: false
next: false
sidebar:
  label: "EngineScreenshotOptions"
  hidden: true
---

<a id="E2E_Engine_EngineScreenshotOptions"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record EngineScreenshotOptions : IEquatable<EngineScreenshotOptions>
```


What `ScreenshotArtifactAsync` captures when it is not the viewport. Upstream's `EngineScreenshotOptions`: `fullPage` is always
true there, so an instance of this type is a full-page capture.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;EngineScreenshotOptions&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/IEngine.cs)

## Constructors

<a id="E2E_Engine_EngineScreenshotOptions__ctor_"></a>
<a id="E2E_Engine_EngineScreenshotOptions__ctor_E2E_Engine_BoundingBox_"></a>

### EngineScreenshotOptions(BoundingBox?)


```csharp
public EngineScreenshotOptions(BoundingBox? Clip = null)
```


What `ScreenshotArtifactAsync` captures when it is not the viewport. Upstream's `EngineScreenshotOptions`: `fullPage` is always
true there, so an instance of this type is a full-page capture.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Clip` | [BoundingBox](/api/E2E.Engine/BoundingBox/) | The part of the page to keep, in CSS pixels from the page's top-left corner: finite, with a width and height above 0, as the harness checked. Keep the part of it on the page; throw `INVALID_ARGUMENT` when none of it is. Null keeps the whole page. |

## Properties

<a id="E2E_Engine_EngineScreenshotOptions_Clip_"></a>
<a id="E2E_Engine_EngineScreenshotOptions_Clip"></a>

### Clip


```csharp
public BoundingBox? Clip { get; init; }
```


The part of the page to keep, in CSS pixels from the page's top-left corner: finite, with a width and height above 0, as the harness checked.
Keep the part of it on the page; throw `INVALID_ARGUMENT` when none of it is. Null keeps the whole page.

**Value:** [BoundingBox](/api/E2E.Engine/BoundingBox/)
