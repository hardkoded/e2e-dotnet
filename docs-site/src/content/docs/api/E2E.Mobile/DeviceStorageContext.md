---
title: "DeviceStorageContext"
description: "Context passed to a device provider's storage hooks in the worker process. Upstream's DeviceStorageContext."
editUrl: false
prev: false
next: false
sidebar:
  label: "DeviceStorageContext"
  hidden: true
---

<a id="E2E_Mobile_DeviceStorageContext"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public sealed record DeviceStorageContext : IEquatable<DeviceStorageContext>
```


Context passed to a device provider's storage hooks in the worker process. Upstream's `DeviceStorageContext`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;DeviceStorageContext&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/DeviceProvider.cs)

## Properties

<a id="E2E_Mobile_DeviceStorageContext_AppId_"></a>
<a id="E2E_Mobile_DeviceStorageContext_AppId"></a>

### AppId


```csharp
public required string AppId { get; init; }
```


Bundle id (iOS) or package name (Android) of the target app.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_DeviceStorageContext_Env_"></a>
<a id="E2E_Mobile_DeviceStorageContext_Env"></a>

### Env


```csharp
public required IReadOnlyDictionary<string, string?> Env { get; init; }
```


The run's environment, as the worker received it.

**Value:** [IReadOnlyDictionary&lt;string, string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

<a id="E2E_Mobile_DeviceStorageContext_OnMutate_"></a>
<a id="E2E_Mobile_DeviceStorageContext_OnMutate"></a>

### OnMutate


```csharp
public Action? OnMutate { get; init; }
```


Call before changing app storage so the engine invalidates stale screen references immediately (upstream's `onMutate`).

**Value:** [Action](https://learn.microsoft.com/dotnet/api/system.action)

<a id="E2E_Mobile_DeviceStorageContext_Platform_"></a>
<a id="E2E_Mobile_DeviceStorageContext_Platform"></a>

### Platform


```csharp
public required MobilePlatform Platform { get; init; }
```


Platform the leased device runs.

**Value:** [MobilePlatform](/api/E2E.Mobile/MobilePlatform/)

<a id="E2E_Mobile_DeviceStorageContext_RunId_"></a>
<a id="E2E_Mobile_DeviceStorageContext_RunId"></a>

### RunId


```csharp
public required string RunId { get; init; }
```


The run id.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_DeviceStorageContext_TargetName_"></a>
<a id="E2E_Mobile_DeviceStorageContext_TargetName"></a>

### TargetName


```csharp
public required string TargetName { get; init; }
```


The target the device serves.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_DeviceStorageContext_Timeout_"></a>
<a id="E2E_Mobile_DeviceStorageContext_Timeout"></a>

### Timeout


```csharp
public required TimeSpan Timeout { get; init; }
```


Remaining budget for this storage operation (upstream's `timeoutMs`).

**Value:** [TimeSpan](https://learn.microsoft.com/dotnet/api/system.timespan)
