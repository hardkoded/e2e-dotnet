---
title: "TouchEmulationScope"
description: "Where touchscreen emulation failed: the window's own session, or a frame of another site. Upstream's 'window' | 'frame'."
editUrl: false
prev: false
next: false
sidebar:
  label: "TouchEmulationScope"
  hidden: true
---

<a id="E2E_Electron_TouchEmulationScope"></a>

Namespace: [E2E.Electron](/api/E2E.Electron/)


```csharp
public enum TouchEmulationScope
```


Where touchscreen emulation failed: the window's own session, or a frame of another site. Upstream's `'window' | 'frame'`.

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/DevTools.cs)

## Fields

<a id="E2E_Electron_TouchEmulationScope_Frame"></a>

### Frame


```csharp
Frame = 1
```


A frame of another site. Upstream's `'frame'`.

**Value:** [TouchEmulationScope](./)

<a id="E2E_Electron_TouchEmulationScope_Window"></a>

### Window


```csharp
Window = 0
```


The window's own session. Upstream's `'window'`.

**Value:** [TouchEmulationScope](./)
