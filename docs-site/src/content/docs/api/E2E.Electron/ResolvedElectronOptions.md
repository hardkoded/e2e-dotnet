---
title: "ResolvedElectronOptions"
description: "The options with defaults applied, checked once at config load. Port of upstream's ResolvedElectronOptions."
editUrl: false
prev: false
next: false
sidebar:
  label: "ResolvedElectronOptions"
  hidden: true
---

<a id="E2E_Electron_ResolvedElectronOptions"></a>

Namespace: [E2E.Electron](/api/E2E.Electron/)


```csharp
public sealed record ResolvedElectronOptions : IEquatable<ResolvedElectronOptions>
```


The options with defaults applied, checked once at config load. Port of upstream's `ResolvedElectronOptions`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;ResolvedElectronOptions&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/ElectronOptions.cs)

## Constructors

<a id="E2E_Electron_ResolvedElectronOptions__ctor_"></a>
<a id="E2E_Electron_ResolvedElectronOptions__ctor_System_String_System_Collections_Generic_IReadOnlyDictionary_System_String_System_String__System_String_System_String_System_Int32_System_Boolean_"></a>

### `ResolvedElectronOptions(string?, IReadOnlyDictionary<string, string>, string?, string, int, bool)`


```csharp
public ResolvedElectronOptions(string? ExecutablePath, IReadOnlyDictionary<string, string> Env, string? Cwd, string TestIdAttribute, int SettleMs, bool Touchscreen = false)
```


The options with defaults applied, checked once at config load. Port of upstream's `ResolvedElectronOptions`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `ExecutablePath` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `Env` | [IReadOnlyDictionary&lt;string, string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2) |  |
| `Cwd` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `TestIdAttribute` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `SettleMs` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |
| `Touchscreen` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) |  |

## Properties

<a id="E2E_Electron_ResolvedElectronOptions_Cwd_"></a>
<a id="E2E_Electron_ResolvedElectronOptions_Cwd"></a>

### Cwd


```csharp
public string? Cwd { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_ResolvedElectronOptions_Env_"></a>
<a id="E2E_Electron_ResolvedElectronOptions_Env"></a>

### Env


```csharp
public IReadOnlyDictionary<string, string> Env { get; init; }
```


**Value:** [IReadOnlyDictionary&lt;string, string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

<a id="E2E_Electron_ResolvedElectronOptions_ExecutablePath_"></a>
<a id="E2E_Electron_ResolvedElectronOptions_ExecutablePath"></a>

### ExecutablePath


```csharp
public string? ExecutablePath { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_ResolvedElectronOptions_SettleMs_"></a>
<a id="E2E_Electron_ResolvedElectronOptions_SettleMs"></a>

### SettleMs


```csharp
public int SettleMs { get; init; }
```


**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Electron_ResolvedElectronOptions_TestIdAttribute_"></a>
<a id="E2E_Electron_ResolvedElectronOptions_TestIdAttribute"></a>

### TestIdAttribute


```csharp
public string TestIdAttribute { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_ResolvedElectronOptions_Touchscreen_"></a>
<a id="E2E_Electron_ResolvedElectronOptions_Touchscreen"></a>

### Touchscreen


```csharp
public bool Touchscreen { get; init; }
```


**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)
