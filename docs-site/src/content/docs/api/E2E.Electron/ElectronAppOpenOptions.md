---
title: "ElectronAppOpenOptions"
description: "What App.OpenAsync(options) takes on an Electron target: arguments and variables of the test's own over the target's for one launch. A running app refuses th..."
editUrl: false
prev: false
next: false
sidebar:
  label: "ElectronAppOpenOptions"
  hidden: true
---

<a id="E2E_Electron_ElectronAppOpenOptions"></a>

Namespace: [E2E.Electron](/api/E2E.Electron/)


```csharp
public record ElectronAppOpenOptions : AppOpenOptions, IEquatable<AppOpenOptions>, IEquatable<ElectronAppOpenOptions>
```


What `App.OpenAsync(options)` takes on an Electron target: arguments and variables of the test's own over the target's for one launch. A
running app refuses them without `Restart`. The next launch uses the target's defaults. Upstream's `ElectronAppOpenOptions`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [AppOpenOptions](/api/E2E/AppOpenOptions/)

**Implements:** [IEquatable&lt;AppOpenOptions&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [IEquatable&lt;ElectronAppOpenOptions&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/Fixtures.cs)

## Properties

<a id="E2E_Electron_ElectronAppOpenOptions_Cwd_"></a>
<a id="E2E_Electron_ElectronAppOpenOptions_Cwd"></a>

### Cwd


```csharp
public string? Cwd { get; init; }
```


The directory the app's process starts in, over the engine's `cwd`: absolute, or relative to the project root.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_ElectronAppOpenOptions_Env_"></a>
<a id="E2E_Electron_ElectronAppOpenOptions_Env"></a>

### Env


```csharp
public IReadOnlyDictionary<string, string>? Env { get; init; }
```


Variables over the engine's `env`. Never `ELECTRON_RUN_AS_NODE` or `NODE_OPTIONS`.

**Value:** [IReadOnlyDictionary&lt;string, string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

<a id="E2E_Electron_ElectronAppOpenOptions_LaunchArguments_"></a>
<a id="E2E_Electron_ElectronAppOpenOptions_LaunchArguments"></a>

### LaunchArguments


```csharp
public IReadOnlyList<string>? LaunchArguments { get; init; }
```


Arguments after the target's `app.launchArguments`: the app's own switches and Chromium's.

**Value:** [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)
