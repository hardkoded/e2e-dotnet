---
title: "ElectronOptionsResolver"
description: ".NET-only holder name (C# has no free functions): the functions and constants of upstream's options.ts."
editUrl: false
prev: false
next: false
sidebar:
  label: "ElectronOptionsResolver"
  hidden: true
---

<a id="E2E_Electron_ElectronOptionsResolver"></a>

Namespace: [E2E.Electron](/api/E2E.Electron/)


```csharp
public static class ElectronOptionsResolver
```


.NET-only holder name (C# has no free functions): the functions and constants of upstream's `options.ts`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

## Properties

<a id="E2E_Electron_ElectronOptionsResolver_RefusedEnv_"></a>
<a id="E2E_Electron_ElectronOptionsResolver_RefusedEnv"></a>

### RefusedEnv


```csharp
public static IReadOnlySet<string> RefusedEnv { get; }
```


Variables no app is started with, whoever sets them, by their upper-case names. Upstream's `REFUSED_ENV`.

**Value:** [IReadOnlySet&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlyset-1)

## Methods

<a id="E2E_Electron_ElectronOptionsResolver_CheckCwd_"></a>
<a id="E2E_Electron_ElectronOptionsResolver_CheckCwd_System_String_System_String_System_String_System_Boolean_"></a>

### CheckCwd(string, string, string?, bool)


```csharp
public static void CheckCwd(string label, string projectRoot, string? cwd, bool testInput)
```


Checks that `cwd` names a directory a process can start in, from the project root. Upstream's `checkCwd`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `label` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `projectRoot` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `cwd` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `testInput` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) |  |

<a id="E2E_Electron_ElectronOptionsResolver_CheckLaunchArguments_"></a>
<a id="E2E_Electron_ElectronOptionsResolver_CheckLaunchArguments_System_Collections_Generic_IReadOnlyList_System_String__"></a>

### `CheckLaunchArguments(IReadOnlyList<string>?)`


```csharp
public static void CheckLaunchArguments(IReadOnlyList<string>? launchArguments)
```


Checks the target's `app.launchArguments`: the app's own switches and Chromium's, none of the engine's. Upstream's `checkLaunchArguments`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `launchArguments` | [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1) |  |

<a id="E2E_Electron_ElectronOptionsResolver_CheckLaunchOptions_"></a>
<a id="E2E_Electron_ElectronOptionsResolver_CheckLaunchOptions_E2E_Electron_ElectronAppOpenOptions_System_String_"></a>

### CheckLaunchOptions(ElectronAppOpenOptions?, string)


```csharp
public static CheckedLaunchOptions CheckLaunchOptions(ElectronAppOpenOptions? options, string projectRoot)
```


What `app.open()` was given, checked: the arguments, variables, and directory one test adds to its launches. Upstream's
`checkLaunchOptions`; the wrong-type checks of its untyped bag are the C# type's.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [ElectronAppOpenOptions](/api/E2E.Electron/ElectronAppOpenOptions/) |  |
| `projectRoot` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [CheckedLaunchOptions](/api/E2E.Electron/CheckedLaunchOptions/)

<a id="E2E_Electron_ElectronOptionsResolver_CwdProblem_"></a>
<a id="E2E_Electron_ElectronOptionsResolver_CwdProblem_System_String_System_String_System_String_"></a>

### CwdProblem(string, string, string?)


```csharp
public static string? CwdProblem(string label, string projectRoot, string? cwd)
```


Why `cwd` names no directory a process can start in, or null when it does. Upstream's `cwdProblem`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `label` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `projectRoot` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `cwd` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_ElectronOptionsResolver_OwnedArgument_"></a>
<a id="E2E_Electron_ElectronOptionsResolver_OwnedArgument_System_String_System_Nullable_System_Boolean__"></a>

### OwnedArgument(string, bool?)


```csharp
public static string? OwnedArgument(string argument, bool? windows = null)
```


Why the engine refuses a launch argument it owns, or null: Chromium's profile directory (every attempt gets an empty one), and the
inspector and the DevTools transport the engine drives the app through (a fixed port would also collide between workers).
Upstream's `ownedArgument`; `windows` stands for `platform === 'win32'`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `argument` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `windows` | [bool?](https://learn.microsoft.com/dotnet/api/system.boolean) |  |

**Returns:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_ElectronOptionsResolver_Resolve_"></a>
<a id="E2E_Electron_ElectronOptionsResolver_Resolve_E2E_Electron_ElectronOptions_"></a>

### Resolve(ElectronOptions?)


```csharp
public static ResolvedElectronOptions Resolve(ElectronOptions? options)
```


Checks the option bag the way every config option is checked. Upstream's `resolveOptions`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [ElectronOptions](/api/E2E.Electron/ElectronOptions/) |  |

**Returns:** [ResolvedElectronOptions](/api/E2E.Electron/ResolvedElectronOptions/)
