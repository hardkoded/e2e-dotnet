---
title: "ElectronPressOptions"
description: "What screen.Keyboard.PressAsync takes on an Electron window. Upstream's ElectronPressOptions (fixtures.ts)."
editUrl: false
prev: false
next: false
sidebar:
  label: "ElectronPressOptions"
  hidden: true
---

<a id="E2E_Electron_ElectronPressOptions"></a>

Namespace: [E2E.Electron](/api/E2E.Electron/)


```csharp
public sealed class ElectronPressOptions : ActionOptions
```


What `screen.Keyboard.PressAsync` takes on an Electron window. Upstream's `ElectronPressOptions` (`fixtures.ts`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [ActionOptions](/api/E2E/ActionOptions/)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/Fixtures.cs)

## Properties

<a id="E2E_Electron_ElectronPressOptions_Native_"></a>
<a id="E2E_Electron_ElectronPressOptions_Native"></a>

### Native


```csharp
public bool Native { get; init; }
```


Sends the key through the operating system to the window, as a keyboard does, so the app's menu takes its accelerators and
`before-input-event` sees the key. macOS only, with Accessibility permission. The window must be shown and be the app's key window.
With the app in the background, only the menu takes the key.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)
