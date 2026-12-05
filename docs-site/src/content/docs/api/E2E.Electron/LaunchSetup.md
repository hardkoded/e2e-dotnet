---
title: "LaunchSetup"
description: "What a launch reads from the run and the attempt. Upstream's LaunchSetup."
editUrl: false
prev: false
next: false
sidebar:
  label: "LaunchSetup"
  hidden: true
---

<a id="E2E_Electron_LaunchSetup"></a>

Namespace: [E2E.Electron](/api/E2E.Electron/)


```csharp
public sealed record LaunchSetup : IEquatable<LaunchSetup>
```


What a launch reads from the run and the attempt. Upstream's `LaunchSetup`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;LaunchSetup&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/AppProcess.cs)

## Constructors

<a id="E2E_Electron_LaunchSetup__ctor_"></a>
<a id="E2E_Electron_LaunchSetup__ctor_System_String_System_String_E2E_Engine_EngineAppInfo_System_Collections_Generic_IReadOnlyDictionary_System_String_System_String__System_String_E2E_Engine_EngineAttemptContext_E2E_Electron_LaunchExtra_"></a>

### `LaunchSetup(string, string, EngineAppInfo, IReadOnlyDictionary<string, string?>, string, EngineAttemptContext, LaunchExtra?)`


```csharp
public LaunchSetup(string Executable, string ProjectRoot, EngineAppInfo App, IReadOnlyDictionary<string, string?> Env, string UserDataDir, EngineAttemptContext Attempt, LaunchExtra? Extra = null)
```


What a launch reads from the run and the attempt. Upstream's `LaunchSetup`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Executable` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The binary to start. |
| `ProjectRoot` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The directory the paths the target names are relative to. |
| `App` | [EngineAppInfo](/api/E2E.Engine/EngineAppInfo/) | The app the target declares. |
| `Env` | [IReadOnlyDictionary&lt;string, string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2) | The run's environment, of which the app gets a few variables. |
| `UserDataDir` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The attempt's own user-data directory. |
| `Attempt` | [EngineAttemptContext](/api/E2E.Engine/EngineAttemptContext/) | The attempt the app logs to. |
| `Extra` | [LaunchExtra](/api/E2E.Electron/LaunchExtra/) | What `electron.launch()` added for this attempt, over the target's arguments and the engine's `env`. |

## Properties

<a id="E2E_Electron_LaunchSetup_App_"></a>
<a id="E2E_Electron_LaunchSetup_App"></a>

### App


```csharp
public EngineAppInfo App { get; init; }
```


The app the target declares.

**Value:** [EngineAppInfo](/api/E2E.Engine/EngineAppInfo/)

<a id="E2E_Electron_LaunchSetup_Attempt_"></a>
<a id="E2E_Electron_LaunchSetup_Attempt"></a>

### Attempt


```csharp
public EngineAttemptContext Attempt { get; init; }
```


The attempt the app logs to.

**Value:** [EngineAttemptContext](/api/E2E.Engine/EngineAttemptContext/)

<a id="E2E_Electron_LaunchSetup_Env_"></a>
<a id="E2E_Electron_LaunchSetup_Env"></a>

### Env


```csharp
public IReadOnlyDictionary<string, string?> Env { get; init; }
```


The run's environment, of which the app gets a few variables.

**Value:** [IReadOnlyDictionary&lt;string, string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

<a id="E2E_Electron_LaunchSetup_Executable_"></a>
<a id="E2E_Electron_LaunchSetup_Executable"></a>

### Executable


```csharp
public string Executable { get; init; }
```


The binary to start.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_LaunchSetup_Extra_"></a>
<a id="E2E_Electron_LaunchSetup_Extra"></a>

### Extra


```csharp
public LaunchExtra? Extra { get; init; }
```


What `electron.launch()` added for this attempt, over the target's arguments and the engine's `env`.

**Value:** [LaunchExtra](/api/E2E.Electron/LaunchExtra/)

<a id="E2E_Electron_LaunchSetup_ProjectRoot_"></a>
<a id="E2E_Electron_LaunchSetup_ProjectRoot"></a>

### ProjectRoot


```csharp
public string ProjectRoot { get; init; }
```


The directory the paths the target names are relative to.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_LaunchSetup_UserDataDir_"></a>
<a id="E2E_Electron_LaunchSetup_UserDataDir"></a>

### UserDataDir


```csharp
public string UserDataDir { get; init; }
```


The attempt's own user-data directory.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
