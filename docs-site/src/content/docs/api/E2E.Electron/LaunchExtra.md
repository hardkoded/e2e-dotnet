---
title: "LaunchExtra"
description: "The arguments and variables one attempt's launches add to the target's own. Upstream's LaunchExtra."
editUrl: false
prev: false
next: false
sidebar:
  label: "LaunchExtra"
  hidden: true
---

<a id="E2E_Electron_LaunchExtra"></a>

Namespace: [E2E.Electron](/api/E2E.Electron/)


```csharp
public sealed record LaunchExtra : IEquatable<LaunchExtra>
```


The arguments and variables one attempt's launches add to the target's own. Upstream's `LaunchExtra`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;LaunchExtra&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/AppProcess.cs)

## Constructors

<a id="E2E_Electron_LaunchExtra__ctor_"></a>
<a id="E2E_Electron_LaunchExtra__ctor_System_Collections_Generic_IReadOnlyList_System_String__System_Collections_Generic_IReadOnlyDictionary_System_String_System_String__System_String_"></a>

### `LaunchExtra(IReadOnlyList<string>, IReadOnlyDictionary<string, string>, string?)`


```csharp
public LaunchExtra(IReadOnlyList<string> Args, IReadOnlyDictionary<string, string> Env, string? Cwd = null)
```


The arguments and variables one attempt's launches add to the target's own. Upstream's `LaunchExtra`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Args` | [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1) | Arguments after the target's. |
| `Env` | [IReadOnlyDictionary&lt;string, string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2) | Variables over the engine's `env`. |
| `Cwd` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The directory the process starts in, over the engine's `cwd`. |

## Properties

<a id="E2E_Electron_LaunchExtra_Args_"></a>
<a id="E2E_Electron_LaunchExtra_Args"></a>

### Args


```csharp
public IReadOnlyList<string> Args { get; init; }
```


Arguments after the target's.

**Value:** [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Electron_LaunchExtra_Cwd_"></a>
<a id="E2E_Electron_LaunchExtra_Cwd"></a>

### Cwd


```csharp
public string? Cwd { get; init; }
```


The directory the process starts in, over the engine's `cwd`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_LaunchExtra_Env_"></a>
<a id="E2E_Electron_LaunchExtra_Env"></a>

### Env


```csharp
public IReadOnlyDictionary<string, string> Env { get; init; }
```


Variables over the engine's `env`.

**Value:** [IReadOnlyDictionary&lt;string, string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)
