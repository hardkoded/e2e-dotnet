---
title: "ElectronEngine"
description: "The Electron engine for e2e: an Electron app's body built with the public DefineEngine(EngineSpec), validated by the same rules and graded by the same capabi..."
editUrl: false
prev: false
next: false
sidebar:
  label: "ElectronEngine"
  hidden: true
---

<a id="E2E_Electron_ElectronEngine"></a>

Namespace: [E2E.Electron](/api/E2E.Electron/)


```csharp
public static class ElectronEngine
```


The Electron engine for e2e: an Electron app's body built with the public [DefineEngine(EngineSpec)](/api/E2E.Engine/EngineManifest/#E2E_Engine_EngineManifest_DefineEngine_E2E_Engine_EngineSpec_), validated by the
same rules and graded by the same capabilities as any other engine. Core imports nothing from here, and this package imports nothing from
another engine and no automation library: it speaks the DevTools protocol itself. Port of upstream's `engine.ts` (`electron()`
and `ElectronEngine`) and `engine-entry.ts`. .NET-only holder name: C# has no free functions, and a method cannot take the
name of its namespace.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/ElectronEngine.cs)

## Fields

<a id="E2E_Electron_ElectronEngine_EngineVersion"></a>

### EngineVersion


```csharp
public const string EngineVersion = "0.1.0"
```


The version of this engine, as upstream reads its package's.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_ElectronEngine_FixtureName"></a>

### FixtureName


```csharp
public const string FixtureName = "electron"
```


The name of the fixture the engine contributes, `Electron`. Upstream's `fixtures: { electron }`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_ElectronEngine_Name"></a>

### Name


```csharp
public const string Name = "electron"
```


The engine's name. Upstream's `name`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_ElectronEngine_Platform"></a>

### Platform


```csharp
public const string Platform = "electron"
```


The platform the engine drives. Upstream's `platform`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

## Methods

<a id="E2E_Electron_ElectronEngine_Create_"></a>
<a id="E2E_Electron_ElectronEngine_Create_E2E_Electron_ElectronOptions_"></a>

### Create(ElectronOptions?)


```csharp
public static EngineHandle Create(ElectronOptions? options = null)
```


Creates one Electron engine. A test launches the app with `app.open()`, on an empty user-data directory of its attempt's own;
`app.restart()` relaunches it on the same data, `context.storage.clear()` quits it and empties the data, leaving it closed until the next `app.open()`, and every test ends with the app quit.
Its windows are the tabs the agent and a window's `activate()` switch between, and the screens of a test's `context`: `screen` stays
on the first, whichever one is active. Upstream's `electron()`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [ElectronOptions](/api/E2E.Electron/ElectronOptions/) | The engine's options. |

**Returns:** [EngineHandle](/api/E2E.Engine/EngineHandle/)

<a id="E2E_Electron_ElectronEngine_Validate_"></a>
<a id="E2E_Electron_ElectronEngine_Validate_E2E_Engine_EngineAppDeclaration_E2E_Engine_EngineValidateOptions_System_String_"></a>

### Validate(EngineAppDeclaration, EngineValidateOptions, string?)


```csharp
public static EngineValidateResult? Validate(EngineAppDeclaration app, EngineValidateOptions options, string? executablePath)
```


An Electron target names the app the Electron binary runs, `app.appPath` (its directory or main script), unless
`executablePath` names a packaged app that knows its own. It has no URL: the app loads its own pages. The identity
is the declared `appPath`, relative and with `/` separators; a packaged app gets none, so declare `app.identity` to tell
two packaged apps of one target apart. Upstream's `validate`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `app` | [EngineAppDeclaration](/api/E2E.Engine/EngineAppDeclaration/) |  |
| `options` | [EngineValidateOptions](/api/E2E.Engine/EngineValidateOptions/) |  |
| `executablePath` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [EngineValidateResult](/api/E2E.Engine/EngineValidateResult/)
