---
title: "BidiOptions"
description: "What the BiDi engine is given: its options, checked once at config load. The app under test is the target's app (url); these options only say which browser t..."
editUrl: false
prev: false
next: false
sidebar:
  label: "BidiOptions"
  hidden: true
---

<a id="E2E_Bidi_BidiOptions"></a>

Namespace: [E2E.Bidi](/api/E2E.Bidi/)


```csharp
public sealed record BidiOptions : IEquatable<BidiOptions>
```


What the BiDi engine is given: its options, checked once at config load. The app under test is the target's `app` (`url`);
these options only say which browser the engine launches and how it reads pages. Port of upstream's `BidiOptions` in
`packages/bidi/src/options.ts`. Every optional value is null when left out, which stands for upstream's `undefined`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;BidiOptions&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Bidi/Options.cs)

## Properties

<a id="E2E_Bidi_BidiOptions_Args_"></a>
<a id="E2E_Bidi_BidiOptions_Args"></a>

### Args


```csharp
public IReadOnlyList<string>? Args { get; init; }
```


Extra command-line arguments for the browser.

**Value:** [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Bidi_BidiOptions_Browser_"></a>
<a id="E2E_Bidi_BidiOptions_Browser"></a>

### Browser


```csharp
public BrowserName? Browser { get; init; }
```


The browser to launch: Chromium (Chrome for Testing, through the chromium-bidi mapper) or Firefox. Default Chromium.

**Value:** `BrowserName?`

<a id="E2E_Bidi_BidiOptions_ExecutablePath_"></a>
<a id="E2E_Bidi_BidiOptions_ExecutablePath"></a>

### ExecutablePath


```csharp
public string? ExecutablePath { get; init; }
```


The browser executable to launch instead of the pinned build the engine downloads: absolute, or relative to the project root.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Bidi_BidiOptions_Settle_"></a>
<a id="E2E_Bidi_BidiOptions_Settle"></a>

### Settle


```csharp
public bool Settle { get; init; }
```


False skips the wait (upstream's `settle: false`). .NET-only split of the `number | false` union.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Bidi_BidiOptions_SettleMilliseconds_"></a>
<a id="E2E_Bidi_BidiOptions_SettleMilliseconds"></a>

### SettleMilliseconds


```csharp
public int? SettleMilliseconds { get; init; }
```


How long the engine waits after an action the agent took before the agent observes again, in milliseconds. A test's own steps never
wait: `expect` polls their outcome. Default 100. Upstream's `settle`, whose `false` is [Settle](#E2E_Bidi_BidiOptions_Settle).

**Value:** [int?](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Bidi_BidiOptions_TestIdAttribute_"></a>
<a id="E2E_Bidi_BidiOptions_TestIdAttribute"></a>

### TestIdAttribute


```csharp
public string? TestIdAttribute { get; init; }
```


The attribute `getByTestId` reads. Default `data-testid`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Bidi_BidiOptions_Viewport_"></a>
<a id="E2E_Bidi_BidiOptions_Viewport"></a>

### Viewport


```csharp
public ViewportSize? Viewport { get; init; }
```


The viewport of every attempt's tabs, in CSS pixels. Default 1280 by 720.

**Value:** [ViewportSize](/api/E2E.Reports/ViewportSize/)
