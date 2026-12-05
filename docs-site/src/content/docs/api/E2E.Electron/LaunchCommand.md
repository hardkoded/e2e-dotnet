---
title: "LaunchCommand"
description: "What a launch starts. Upstream's LaunchCommand in launcher.ts."
editUrl: false
prev: false
next: false
sidebar:
  label: "LaunchCommand"
  hidden: true
---

<a id="E2E_Electron_LaunchCommand"></a>

Namespace: [E2E.Electron](/api/E2E.Electron/)


```csharp
public sealed record LaunchCommand : IEquatable<LaunchCommand>
```


What a launch starts. Upstream's `LaunchCommand` in `launcher.ts`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;LaunchCommand&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/ElectronProcess.cs)

## Constructors

<a id="E2E_Electron_LaunchCommand__ctor_"></a>
<a id="E2E_Electron_LaunchCommand__ctor_System_String_System_Collections_Generic_IReadOnlyList_System_String__System_String_System_Collections_Generic_IReadOnlyDictionary_System_String_System_String__"></a>

### `LaunchCommand(string, IReadOnlyList<string>, string, IReadOnlyDictionary<string, string>)`


```csharp
public LaunchCommand(string Executable, IReadOnlyList<string> Args, string Cwd, IReadOnlyDictionary<string, string> Env)
```


What a launch starts. Upstream's `LaunchCommand` in `launcher.ts`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Executable` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `Args` | [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1) |  |
| `Cwd` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `Env` | [IReadOnlyDictionary&lt;string, string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2) |  |

## Properties

<a id="E2E_Electron_LaunchCommand_Args_"></a>
<a id="E2E_Electron_LaunchCommand_Args"></a>

### Args


```csharp
public IReadOnlyList<string> Args { get; init; }
```


**Value:** [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Electron_LaunchCommand_Cwd_"></a>
<a id="E2E_Electron_LaunchCommand_Cwd"></a>

### Cwd


```csharp
public string Cwd { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_LaunchCommand_Env_"></a>
<a id="E2E_Electron_LaunchCommand_Env"></a>

### Env


```csharp
public IReadOnlyDictionary<string, string> Env { get; init; }
```


**Value:** [IReadOnlyDictionary&lt;string, string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

<a id="E2E_Electron_LaunchCommand_Executable_"></a>
<a id="E2E_Electron_LaunchCommand_Executable"></a>

### Executable


```csharp
public string Executable { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
