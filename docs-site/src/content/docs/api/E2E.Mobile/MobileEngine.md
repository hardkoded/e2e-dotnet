---
title: "MobileEngine"
description: "The agent-device engine for e2e: a mobile body built as Engine<T> (MobileWorkerData), validated by the same rules and graded by the same capabilities as any..."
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


The agent-device engine for e2e: a mobile body built as `Engine<T>` ([MobileWorkerData](/api/E2E.Mobile/MobileWorkerData/)), validated by the
same rules and graded by the same capabilities as any other engine. Upstream's `mobile()` in `@e2e-dev/mobile` `engine.ts`; it
contributes the [Device](/api/E2E.Mobile/Device/) members on `context` and as the deprecated `device` alias, the way the browser engine
contributes `browser`. .NET-only holder name: C# has no free functions. A worker owns one `MobileSurface` per worker
(`MobileWorkerScope`) over the `MobileRuntime` every worker shares, as upstream's `buildEngine` assembles
its engine over a `MobileRuntime` (`worker.ts`) whose `startWorker` drives an `AgentDeviceSurface` (`surface.ts`).
[MobileEngineAdapter](/api/E2E.Mobile/MobileEngineAdapter/) remains the in-tree [IEngine](/api/E2E.Engine/IEngine/) the fixture hosts and the standalone
hosts still start sessions on, until #4431 moves them and retires [MobileEngineAdapter](/api/E2E.Mobile/MobileEngineAdapter/).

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


The name of the deprecated fixture alias the engine adds beside `context`, [Device](/api/E2E.Mobile/Device/): the same members as `context`.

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
public static Engine<MobileWorkerData> Create(MobileOptions options)
```


Creates one agent-device engine: one device per worker; a test launches the pinned app with `app.open()`. Upstream's
`mobile(options)`. Core opens it through `Prepare`, which binds one device per worker slot and hands each worker its
[MobileWorkerData](/api/E2E.Mobile/MobileWorkerData/), and `Start`, whose `EngineWorker.Open` returns one attempt's `EngineSessionHandle`. Its
`Extend` adds the device members on `context` (and the deprecated `device` alias), the metadata naming the device, the app's
builds, the screen's viewport and selector, and the keyboard's `IsShownAsync`. A device keeps permissions, keychain, and installed apps
from one attempt to the next. Contract v2 has no manifest `selectsDevice`, `grantsAllPermissions`, `isolation`, or
`workers` fact: `Prepare` reports the workers it bound and their limit, the pool reads `E2E_DEVICE` itself, and the app's
permissions (`all` included) are read as declared.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [MobileOptions](/api/E2E.Mobile/MobileOptions/) | The engine's options. Needs a platform. |

**Returns:** `Engine<MobileWorkerData>`

**Exceptions**

| Type | Condition |
| --- | --- |
| [ConfigurationException](/api/E2E/ConfigurationException/) | `INVALID_CONFIG`: the options are invalid. |
