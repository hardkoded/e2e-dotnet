---
title: "BrowserLocatorOptions"
description: "Options of Locator. Upstream's { within } options of browser.locator."
editUrl: false
prev: false
next: false
sidebar:
  label: "BrowserLocatorOptions"
  hidden: true
---

<a id="E2E_BrowserLocatorOptions"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed class BrowserLocatorOptions
```


Options of `Locator`. Upstream's `{ within }` options of `browser.locator`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Run/Browser.cs)

## Properties

<a id="E2E_BrowserLocatorOptions_Within_"></a>
<a id="E2E_BrowserLocatorOptions_Within"></a>

### Within


```csharp
public Locator? Within { get; init; }
```


A locator from [Screen](/api/E2E/Screen/) or [Browser](/api/E2E/Browser/), filtered or not: the selector runs from each element it matches. One
from [FrameScreen](/api/E2E/FrameScreen/) keeps its frame, so the result is inside that frame.

**Value:** [Locator](/api/E2E/Locator/)
