---
title: "WebNavigateOptions"
description: "What Screen.NavigateAsync(url, options) takes on a web screen: the Timeout and the event the navigation waits for. Upstream's ActionOptions & { waitUntil?: N..."
editUrl: false
prev: false
next: false
sidebar:
  label: "WebNavigateOptions"
  hidden: true
---

<a id="E2E_Engine_WebNavigateOptions"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed class WebNavigateOptions : ActionOptions
```


What `Screen.NavigateAsync(url, options)` takes on a web screen: the [Timeout](/api/E2E/ActionOptions/#E2E_ActionOptions_Timeout) and the event the
navigation waits for. Upstream's `ActionOptions & { waitUntil?: NavigationEvent }` (`web/fixtures.ts`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [ActionOptions](/api/E2E/ActionOptions/)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/WebFixtures.cs)

## Properties

<a id="E2E_Engine_WebNavigateOptions_WaitUntil_"></a>
<a id="E2E_Engine_WebNavigateOptions_WaitUntil"></a>

### WaitUntil


```csharp
public GotoWaitUntil? WaitUntil { get; init; }
```


The event that ends the wait. Default: [DomContentLoaded](/api/E2E/GotoWaitUntil/#E2E_GotoWaitUntil_DomContentLoaded), so a stalled image does not hold the step.

**Value:** `GotoWaitUntil?`
