---
title: "ElectronFixtures"
description: "What a session on an ElectronEngineAdapter holds beside Screen and App: the Electron fixture. Upstream's ElectronFixtures."
editUrl: false
prev: false
next: false
sidebar:
  label: "ElectronFixtures"
  hidden: true
---

<a id="E2E_Electron_ElectronFixtures"></a>

Namespace: [E2E.Electron](/api/E2E.Electron/)


```csharp
public sealed class ElectronFixtures
```


What a session on an [ElectronEngineAdapter](/api/E2E.Electron/ElectronEngineAdapter/) holds beside `Screen` and `App`: the [Electron](#E2E_Electron_ElectronFixtures_Electron) fixture. Upstream's `ElectronFixtures`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/Fixtures.cs)

## Properties

<a id="E2E_Electron_ElectronFixtures_Electron_"></a>
<a id="E2E_Electron_ElectronFixtures_Electron"></a>

### Electron


```csharp
public Electron Electron { get; }
```


What a test asks of the Electron app itself: its windows, input, the main process.

**Value:** [Electron](/api/E2E.Electron/Electron/)
