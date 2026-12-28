---
title: "EngineStorageData"
description: "Persisted storage (upstream's EngineStorageData, engine/index.ts): opaque bytes an engine can save from a session and restore into another. The harness encry..."
editUrl: false
prev: false
next: false
sidebar:
  label: "EngineStorageData"
  hidden: true
---

<a id="E2E_EngineStorageData"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed record EngineStorageData : IEquatable<EngineStorageData>
```


Persisted storage (upstream's `EngineStorageData`, `engine/index.ts`): opaque bytes an engine can save from a session and
restore into another. The harness encrypts the bytes at rest; the run's session store binds them to the engine, its version, the
platform, and the app. `Data` is a [Blob](/api/E2E.Engine/Blob/) the harness never inspects: `context.storage.get()`
hands it to a program, and `storage.set()` and `launch({ storage })` give it back to the engine.
`ExpiresAt` is an ISO-8601 time from which the storage is known to be invalid, when the engine declares one.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;EngineStorageData&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/EngineStorageData.cs)

## Constructors

<a id="E2E_EngineStorageData__ctor_"></a>
<a id="E2E_EngineStorageData__ctor_E2E_Engine_Blob_System_String_"></a>

### EngineStorageData(Blob, string?)


```csharp
public EngineStorageData(Blob Data, string? ExpiresAt = null)
```


Persisted storage (upstream's `EngineStorageData`, `engine/index.ts`): opaque bytes an engine can save from a session and
restore into another. The harness encrypts the bytes at rest; the run's session store binds them to the engine, its version, the
platform, and the app. `Data` is a [Blob](/api/E2E.Engine/Blob/) the harness never inspects: `context.storage.get()`
hands it to a program, and `storage.set()` and `launch({ storage })` give it back to the engine.
`ExpiresAt` is an ISO-8601 time from which the storage is known to be invalid, when the engine declares one.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Data` | [Blob](/api/E2E.Engine/Blob/) |  |
| `ExpiresAt` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

## Properties

<a id="E2E_EngineStorageData_Data_"></a>
<a id="E2E_EngineStorageData_Data"></a>

### Data


```csharp
public Blob Data { get; init; }
```


**Value:** [Blob](/api/E2E.Engine/Blob/)

<a id="E2E_EngineStorageData_ExpiresAt_"></a>
<a id="E2E_EngineStorageData_ExpiresAt"></a>

### ExpiresAt


```csharp
public string? ExpiresAt { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
