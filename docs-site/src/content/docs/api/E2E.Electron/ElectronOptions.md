---
title: "ElectronOptions"
description: "Options of the Electron engine: what the engine is given. The app under test is the target's app (appPath, launchArguments); these options only say how the e..."
editUrl: false
prev: false
next: false
sidebar:
  label: "ElectronOptions"
  hidden: true
---

<a id="E2E_Electron_ElectronOptions"></a>

Namespace: [E2E.Electron](/api/E2E.Electron/)


```csharp
public sealed record ElectronOptions : IEquatable<ElectronOptions>
```


Options of the Electron engine: what the engine is given. The app under test is the target's `app` (`appPath`,
`launchArguments`); these options only say how the engine starts Electron and reads its windows. Port of upstream's
`ElectronOptions` in `options.ts`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;ElectronOptions&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/ElectronOptions.cs)

## Properties

<a id="E2E_Electron_ElectronOptions_Cwd_"></a>
<a id="E2E_Electron_ElectronOptions_Cwd"></a>

### Cwd


```csharp
public string? Cwd { get; init; }
```


The directory the app's process starts in: absolute, or relative to the project root. Default: the project root.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_ElectronOptions_Env_"></a>
<a id="E2E_Electron_ElectronOptions_Env"></a>

### Env


```csharp
public IReadOnlyDictionary<string, string>? Env { get; init; }
```


Variables added to the app's environment. The app does not get the run's environment, only what a process needs to start and draw
(`PATH`, `HOME`, the locale, the display): pass anything else it reads here.

**Value:** [IReadOnlyDictionary&lt;string, string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

<a id="E2E_Electron_ElectronOptions_ExecutablePath_"></a>
<a id="E2E_Electron_ElectronOptions_ExecutablePath"></a>

### ExecutablePath


```csharp
public string? ExecutablePath { get; init; }
```


The executable to start: a packaged app's binary, or an Electron binary of your own; relative to the project root. Default: the
`electron` package installed in the project, which runs the target's `app.appPath`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_ElectronOptions_Settle_"></a>
<a id="E2E_Electron_ElectronOptions_Settle"></a>

### Settle


```csharp
public bool Settle { get; init; }
```


False skips the wait (upstream's `settle: false`). .NET-only split of the `number | false` union.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Electron_ElectronOptions_SettleMilliseconds_"></a>
<a id="E2E_Electron_ElectronOptions_SettleMilliseconds"></a>

### SettleMilliseconds


```csharp
public int? SettleMilliseconds { get; init; }
```


How long the engine waits after an action the agent took before the agent observes again, in milliseconds. A test's own steps never
wait: `expect` polls their outcome. Default 100. Upstream's `settle`, whose `false` is [Settle](#E2E_Electron_ElectronOptions_Settle).

**Value:** [int?](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Electron_ElectronOptions_TestIdAttribute_"></a>
<a id="E2E_Electron_ElectronOptions_TestIdAttribute"></a>

### TestIdAttribute


```csharp
public string? TestIdAttribute { get; init; }
```


The attribute `getByTestId` reads. Default `data-testid`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_ElectronOptions_Touchscreen_"></a>
<a id="E2E_Electron_ElectronOptions_Touchscreen"></a>

### Touchscreen


```csharp
public bool? Touchscreen { get; init; }
```


Emulates a touchscreen in every window. `tap()`, `doubleTap()`, `check()`, `uncheck()`, `longPress()`,
`dragTo()`, `swipe()`, and the taps at a point send touch events; `click()`, `dblclick()`, `hover()`,
`secondaryTap()`, `screen.mouse`, and every other pointer action stay mouse input. Default `false`. Upstream's
`touchscreen`.

**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)
