---
title: "ElectronLaunchOptions"
description: "What electron.launch adds to the target's own launch arguments and the engine's env. Upstream's ElectronLaunchOptions."
editUrl: false
prev: false
next: false
sidebar:
  label: "ElectronLaunchOptions"
  hidden: true
---

<a id="E2E_Electron_ElectronLaunchOptions"></a>

Namespace: [E2E.Electron](/api/E2E.Electron/)


```csharp
public sealed record ElectronLaunchOptions : IEquatable<ElectronLaunchOptions>
```


What `electron.launch` adds to the target's own launch arguments and the engine's `env`. Upstream's `ElectronLaunchOptions`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;ElectronLaunchOptions&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/Fixtures.cs)

## Properties

<a id="E2E_Electron_ElectronLaunchOptions_Cwd_"></a>
<a id="E2E_Electron_ElectronLaunchOptions_Cwd"></a>

### Cwd


```csharp
public string? Cwd { get; init; }
```


The directory the app's process starts in, over the engine's `cwd`: absolute, or relative to the project root.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_ElectronLaunchOptions_Env_"></a>
<a id="E2E_Electron_ElectronLaunchOptions_Env"></a>

### Env


```csharp
public IReadOnlyDictionary<string, string>? Env { get; init; }
```


Variables over the engine's `env`. Never `ELECTRON_RUN_AS_NODE` or `NODE_OPTIONS`.

**Value:** [IReadOnlyDictionary&lt;string, string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

<a id="E2E_Electron_ElectronLaunchOptions_LaunchArguments_"></a>
<a id="E2E_Electron_ElectronLaunchOptions_LaunchArguments"></a>

### LaunchArguments


```csharp
public IReadOnlyList<string>? LaunchArguments { get; init; }
```


Arguments after the target's `app.launchArguments`: the app's own switches and Chromium's.

**Value:** [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Electron_ElectronLaunchOptions_Timeout_"></a>
<a id="E2E_Electron_ElectronLaunchOptions_Timeout"></a>

### Timeout


```csharp
public TimeSpan? Timeout { get; init; }
```


How long the launch may take. Default: the test's timeout.

**Value:** [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan)
