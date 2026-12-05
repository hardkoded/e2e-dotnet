---
title: "CheckedLaunchOptions"
description: "What electron.launch() was given, checked. Upstream's return shape of checkLaunchOptions."
editUrl: false
prev: false
next: false
sidebar:
  label: "CheckedLaunchOptions"
  hidden: true
---

<a id="E2E_Electron_CheckedLaunchOptions"></a>

Namespace: [E2E.Electron](/api/E2E.Electron/)


```csharp
public sealed record CheckedLaunchOptions : IEquatable<CheckedLaunchOptions>
```


What `electron.launch()` was given, checked. Upstream's return shape of `checkLaunchOptions`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;CheckedLaunchOptions&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/ElectronOptions.cs)

## Constructors

<a id="E2E_Electron_CheckedLaunchOptions__ctor_"></a>
<a id="E2E_Electron_CheckedLaunchOptions__ctor_System_Collections_Generic_IReadOnlyList_System_String__System_Collections_Generic_IReadOnlyDictionary_System_String_System_String__System_String_"></a>

### `CheckedLaunchOptions(IReadOnlyList<string>, IReadOnlyDictionary<string, string>, string?)`


```csharp
public CheckedLaunchOptions(IReadOnlyList<string> Args, IReadOnlyDictionary<string, string> Env, string? Cwd)
```


What `electron.launch()` was given, checked. Upstream's return shape of `checkLaunchOptions`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Args` | [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1) |  |
| `Env` | [IReadOnlyDictionary&lt;string, string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2) |  |
| `Cwd` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

## Properties

<a id="E2E_Electron_CheckedLaunchOptions_Args_"></a>
<a id="E2E_Electron_CheckedLaunchOptions_Args"></a>

### Args


```csharp
public IReadOnlyList<string> Args { get; init; }
```


**Value:** [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Electron_CheckedLaunchOptions_Cwd_"></a>
<a id="E2E_Electron_CheckedLaunchOptions_Cwd"></a>

### Cwd


```csharp
public string? Cwd { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_CheckedLaunchOptions_Env_"></a>
<a id="E2E_Electron_CheckedLaunchOptions_Env"></a>

### Env


```csharp
public IReadOnlyDictionary<string, string> Env { get; init; }
```


**Value:** [IReadOnlyDictionary&lt;string, string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)
