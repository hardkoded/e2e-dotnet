---
title: "ElectronUrlExpectOptions"
description: "The options of toHaveURL. Upstream's inline { ignoreCase, timeout } option bag."
editUrl: false
prev: false
next: false
sidebar:
  label: "ElectronUrlExpectOptions"
  hidden: true
---

<a id="E2E_Electron_ElectronUrlExpectOptions"></a>

Namespace: [E2E.Electron](/api/E2E.Electron/)


```csharp
public sealed record ElectronUrlExpectOptions : ElectronExpectOptions, IEquatable<ElectronExpectOptions>, IEquatable<ElectronUrlExpectOptions>
```


The options of `toHaveURL`. Upstream's inline `{ ignoreCase, timeout }` option bag.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [ElectronExpectOptions](/api/E2E.Electron/ElectronExpectOptions/)

**Implements:** [IEquatable&lt;ElectronExpectOptions&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [IEquatable&lt;ElectronUrlExpectOptions&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/Fixtures.cs)

## Properties

<a id="E2E_Electron_ElectronUrlExpectOptions_IgnoreCase_"></a>
<a id="E2E_Electron_ElectronUrlExpectOptions_IgnoreCase"></a>

### IgnoreCase


```csharp
public bool? IgnoreCase { get; init; }
```


Whether the comparison ignores case.

**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)
