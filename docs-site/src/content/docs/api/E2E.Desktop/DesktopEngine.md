---
title: "DesktopEngine"
description: "The desktop engine for e2e: a desktop app's engine, an Engine<T> whose handle declares what it can do and is graded by the members it declares, as any other..."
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


The desktop engine for e2e: a desktop app's engine, an `Engine<T>` whose handle declares what it can do and is graded by
the members it declares, as any other engine. It drives the target's macOS or Windows app on this machine, one context at a time. A test launches
the app with `app.open()`; every test ends with the app quit. A run that includes this target stops before any test starts on any OS but
macOS and Windows. Port of upstream's `desktop()` in `@e2e-dev/desktop` (`engine.ts`). .NET-only holder name: C# has no free
functions, and a method cannot take the name of its namespace.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/DesktopEngine.cs)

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


The name of the deprecated fixture the engine contributes. Upstream's `fixtures: { desktop }`.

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
public static Engine<DesktopWorkerData> Create(DesktopOptions? options = null)
```


Creates one desktop engine. Its platform label is the OS it runs on (`macos` or `windows`). A test launches the app with
`app.open()`; every test ends with the app quit. A config can load on any OS, but preparation rejects an unsupported host before the
first test. Upstream's `desktop()`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [DesktopOptions](/api/E2E.Desktop/DesktopOptions/) | The engine's options. |

**Returns:** `Engine<DesktopWorkerData>`

<a id="E2E_Desktop_DesktopEngine_Validate_"></a>
<a id="E2E_Desktop_DesktopEngine_Validate_E2E_Engine_EngineAppDeclaration_E2E_Engine_EngineValidateOptions_System_String_"></a>

### Validate(EngineAppDeclaration, EngineValidateOptions, string)


```csharp
public static void Validate(EngineAppDeclaration app, EngineValidateOptions options, string platform)
```


A desktop target launches an app: `bundleId` names an installed one (a bundle id or an app name on macOS, an executable's name on
Windows), or `appPath` names a built `.app` bundle or `.exe`. Either extension passes here, since a config loads on any OS;
`init` refuses the other OS's. The identity that binds saved sessions is the bundle id, else the build path. Upstream's
`validateDesktopApp` in `app.ts`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `app` | [EngineAppDeclaration](/api/E2E.Engine/EngineAppDeclaration/) | The target's declared `app`. |
| `options` | [EngineValidateOptions](/api/E2E.Engine/EngineValidateOptions/) | The engine contract's validate options. |
| `platform` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The OS the engine drives: `macos` or `windows`. |
