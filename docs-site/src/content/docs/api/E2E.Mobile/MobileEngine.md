---
title: "MobileEngine"
description: "The agent-device engine for e2e: a mobile body built with the public DefineEngine(EngineSpec), validated by the same rules and graded by the same capabilitie..."
editUrl: false
prev: false
next: false
sidebar:
  label: "MobileEngine"
  hidden: true
---

<a id="E2E_Mobile_MobileEngine"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public static class MobileEngine
```


The agent-device engine for e2e: a mobile body built with the public [DefineEngine(EngineSpec)](/api/E2E.Engine/EngineManifest/#E2E_Engine_EngineManifest_DefineEngine_E2E_Engine_EngineSpec_), validated by the same
rules and graded by the same capabilities as any other engine. Upstream's `mobile()` in `@e2e-dev/mobile` `engine.ts`; it
contributes the `device` fixture the way the browser engine contributes `browser`. .NET-only holder name: C# has no free
functions. The handle owns one `MobileSurface` per worker (`MobileWorkerScope`) over the
`MobileRuntime` every worker shares, as upstream's `buildEngine` assembles its engine over a
`MobileRuntime` (`worker.ts`) whose `startWorker` drives an `AgentDeviceSurface` (`surface.ts`).
[MobileEngineAdapter](/api/E2E.Mobile/MobileEngineAdapter/) remains the in-tree [IEngine](/api/E2E.Engine/IEngine/) the fixture hosts and the standalone
hosts still start sessions on, until #3019 retires [IEngine](/api/E2E.Engine/IEngine/).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/MobileEngine.cs)

## Fields

<a id="E2E_Mobile_MobileEngine_EngineVersion"></a>

### EngineVersion


```csharp
public const string EngineVersion = "0.11.0"
```


The version of the engine, as upstream's `@e2e-dev/mobile` numbers the surface this one follows.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_MobileEngine_FixtureName"></a>

### FixtureName


```csharp
public const string FixtureName = "device"
```


The name of the deprecated fixture the engine contributes, `Device`: the same members as [MobileContext](/api/E2E.Mobile/MobileContext/).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_MobileEngine_Name"></a>

### Name


```csharp
public const string Name = "mobile"
```


The engine's name, `mobile`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

## Methods

<a id="E2E_Mobile_MobileEngine_Create_"></a>
<a id="E2E_Mobile_MobileEngine_Create_E2E_Mobile_MobileOptions_"></a>

### Create(MobileOptions)


```csharp
public static EngineHandle Create(MobileOptions options)
```


Creates one agent-device engine: one device session per worker; a test launches the pinned app with `app.open()`. Upstream's
`mobile(options)`. The handle declares the device's `selectsDevice` and `grantsAllPermissions`,
serves one worker per device the options name, and keeps its worker fixtures across attempts
([Worker](/api/E2E.Engine/EngineIsolation/#E2E_Engine_EngineIsolation_Worker)): a device keeps permissions, keychain, and installed apps from one attempt to the next.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [MobileOptions](/api/E2E.Mobile/MobileOptions/) | The engine's options. Needs a platform. |

**Returns:** [EngineHandle](/api/E2E.Engine/EngineHandle/)

**Exceptions**

| Type | Condition |
| --- | --- |
| [ConfigurationException](/api/E2E/ConfigurationException/) | `INVALID_CONFIG`: the options are invalid. |
