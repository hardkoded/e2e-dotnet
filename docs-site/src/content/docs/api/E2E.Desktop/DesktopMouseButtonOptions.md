---
title: "DesktopMouseButtonOptions"
description: "Options for DownAsync and UpAsync. Upstream's DesktopMouseButtonOptions."
editUrl: false
prev: false
next: false
sidebar:
  label: "DesktopMouseButtonOptions"
  hidden: true
---

<a id="E2E_Desktop_DesktopMouseButtonOptions"></a>

Namespace: [E2E.Desktop](/api/E2E.Desktop/)


```csharp
public sealed class DesktopMouseButtonOptions : ActionOptions
```


Options for `DownAsync` and `UpAsync`. Upstream's `DesktopMouseButtonOptions`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [ActionOptions](/api/E2E/ActionOptions/)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/DesktopContext.cs)

## Properties

<a id="E2E_Desktop_DesktopMouseButtonOptions_Button_"></a>
<a id="E2E_Desktop_DesktopMouseButtonOptions_Button"></a>

### Button


```csharp
public DesktopMouseButton? Button { get; init; }
```


The button to press or release. Default [Left](/api/E2E.Desktop/DesktopMouseButton/#E2E_Desktop_DesktopMouseButton_Left).

**Value:** `DesktopMouseButton?`
