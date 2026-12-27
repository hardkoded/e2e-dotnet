---
title: "ElectronExpectOptions"
description: "The options of an expect(screen) matcher of an Electron window: how long it polls. Upstream's inline { timeout } option bag."
editUrl: false
prev: false
next: false
sidebar:
  label: "ElectronExpectOptions"
  hidden: true
---

<a id="E2E_Electron_ElectronExpectOptions"></a>

Namespace: [E2E.Electron](/api/E2E.Electron/)


```csharp
public record ElectronExpectOptions : IEquatable<ElectronExpectOptions>
```


The options of an `expect(screen)` matcher of an Electron window: how long it polls. Upstream's inline `{ timeout }` option bag.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;ElectronExpectOptions&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

**Derived:** [ElectronUrlExpectOptions](/api/E2E.Electron/ElectronUrlExpectOptions/)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/Fixtures.cs)

## Properties

<a id="E2E_Electron_ElectronExpectOptions_Timeout_"></a>
<a id="E2E_Electron_ElectronExpectOptions_Timeout"></a>

### Timeout


```csharp
public TimeSpan? Timeout { get; init; }
```


How long to poll, instead of the assertion timeout. Zero polls until the step's own end.

**Value:** [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan)
