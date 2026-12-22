---
title: "MobileNavigateOptions"
description: "What Screen.NavigateAsync(url, options) takes on a device. Upstream's MobileNavigateOptions (mobile/fixtures.ts)."
editUrl: false
prev: false
next: false
sidebar:
  label: "MobileNavigateOptions"
  hidden: true
---

<a id="E2E_Mobile_MobileNavigateOptions"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public sealed class MobileNavigateOptions : ActionOptions
```


What `Screen.NavigateAsync(url, options)` takes on a device. Upstream's `MobileNavigateOptions` (`mobile/fixtures.ts`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [ActionOptions](/api/E2E/ActionOptions/)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/MobileFixtures.cs)

## Properties

<a id="E2E_Mobile_MobileNavigateOptions_App_"></a>
<a id="E2E_Mobile_MobileNavigateOptions_App"></a>

### App


```csharp
public string? App { get; init; }
```


The app the link opens into, by bundle id, package, or display name; default the pinned app. On Android without one, the OS routes the link.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
