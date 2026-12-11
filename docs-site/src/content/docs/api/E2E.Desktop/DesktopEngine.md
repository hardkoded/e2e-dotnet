---
title: "DesktopEngine"
description: "The desktop engine for e2e: a macOS app's body built with the public DefineEngine(EngineSpec), validated by the same rules and graded by the same capabilitie..."
editUrl: false
prev: false
next: false
sidebar:
  label: "DesktopEngine"
  hidden: true
---

<a id="E2E_Desktop_DesktopEngine"></a>

Namespace: [E2E.Desktop](/api/E2E.Desktop/)


```csharp
public static class DesktopEngine
```


The desktop engine for e2e: a macOS app's body built with the public [DefineEngine(EngineSpec)](/api/E2E.Engine/EngineManifest/#E2E_Engine_EngineManifest_DefineEngine_E2E_Engine_EngineSpec_), validated by the same rules
and graded by the same capabilities as any other engine. It drives the target's macOS app on this machine, one worker at a time. A test
launches the app with `app.open()`; every test ends with the app quit. A run that includes this target stops before any test starts on
any OS but macOS. Port of upstream's `desktop()` in `@e2e-dev/desktop` (`engine.ts`). .NET-only holder name: C# has no free
functions, and a method cannot take the name of its namespace.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/obj/Release/net10.0/System.Text.RegularExpressions.Generator/System.Text.RegularExpressions.Generator.RegexGenerator/RegexGenerator.g.cs)

## Fields

<a id="E2E_Desktop_DesktopEngine_EngineVersion"></a>

### EngineVersion


```csharp
public const string EngineVersion = "0.0.1"
```


The version of the engine. Upstream's `version`, read from its `package.json`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Desktop_DesktopEngine_FixtureName"></a>

### FixtureName


```csharp
public const string FixtureName = "desktop"
```


The name of the fixture the engine contributes, [Desktop](/api/E2E.Desktop/Desktop/). Upstream's `fixtures: { desktop }`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Desktop_DesktopEngine_Name"></a>

### Name


```csharp
public const string Name = "desktop"
```


The engine's name. Upstream's `name`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

## Methods

<a id="E2E_Desktop_DesktopEngine_Create_"></a>
<a id="E2E_Desktop_DesktopEngine_Create_E2E_Desktop_DesktopOptions_"></a>

### Create(DesktopOptions?)


```csharp
public static EngineHandle Create(DesktopOptions? options = null)
```


Creates one desktop engine. A test launches the app with `app.open()`; every test ends with the app quit. Upstream's `desktop()`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [DesktopOptions](/api/E2E.Desktop/DesktopOptions/) | The engine's options. |

**Returns:** [EngineHandle](/api/E2E.Engine/EngineHandle/)

<a id="E2E_Desktop_DesktopEngine_Validate_"></a>
<a id="E2E_Desktop_DesktopEngine_Validate_E2E_Engine_EngineAppDeclaration_E2E_Engine_EngineValidateOptions_"></a>

### Validate(EngineAppDeclaration, EngineValidateOptions)


```csharp
public static EngineValidateResult? Validate(EngineAppDeclaration app, EngineValidateOptions options)
```


A desktop target launches an app: `bundleId` names an installed one (a bundle id or an app name), or `appPath` names a built
`.app` bundle or `.exe`. Either extension passes here, since a config loads on any OS; `init` refuses the other OS's.
Upstream's `validate`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `app` | [EngineAppDeclaration](/api/E2E.Engine/EngineAppDeclaration/) |  |
| `options` | [EngineValidateOptions](/api/E2E.Engine/EngineValidateOptions/) |  |

**Returns:** [EngineValidateResult?](/api/E2E.Engine/EngineValidateResult/)
