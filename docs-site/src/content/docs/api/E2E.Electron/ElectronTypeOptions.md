---
title: "ElectronTypeOptions"
description: "What screen.Keyboard.TypeAsync takes on an Electron window. Upstream's ElectronTypeOptions (fixtures.ts)."
editUrl: false
prev: false
next: false
sidebar:
  label: "ElectronTypeOptions"
  hidden: true
---

<a id="E2E_Electron_ElectronTypeOptions"></a>

Namespace: [E2E.Electron](/api/E2E.Electron/)


```csharp
public sealed class ElectronTypeOptions : ActionOptions
```


What `screen.Keyboard.TypeAsync` takes on an Electron window. Upstream's `ElectronTypeOptions` (`fixtures.ts`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [ActionOptions](/api/E2E/ActionOptions/)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/Fixtures.cs)

## Properties

<a id="E2E_Electron_ElectronTypeOptions_Delay_"></a>
<a id="E2E_Electron_ElectronTypeOptions_Delay"></a>

### Delay


```csharp
public TimeSpan? Delay { get; init; }
```


The wait between keys. Default: none.

**Value:** [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan)
