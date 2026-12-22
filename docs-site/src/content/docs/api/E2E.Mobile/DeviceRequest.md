---
title: "DeviceRequest"
description: "What the engine asks a provider for: one device for one worker slot of a run."
editUrl: false
prev: false
next: false
sidebar:
  label: "DeviceRequest"
  hidden: true
---

<a id="E2E_Mobile_DeviceRequest"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public sealed record DeviceRequest : IEquatable<DeviceRequest>
```


What the engine asks a provider for: one device for one worker slot of a run.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;DeviceRequest&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/DeviceProvider.cs)

## Properties

<a id="E2E_Mobile_DeviceRequest_AgentDeviceVersion_"></a>
<a id="E2E_Mobile_DeviceRequest_AgentDeviceVersion"></a>

### AgentDeviceVersion


```csharp
public required string AgentDeviceVersion { get; init; }
```


The agent-device version this engine's client speaks, for a provider that picks the daemon version it
starts: a daemon of another version may answer the same commands differently.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_DeviceRequest_App_"></a>
<a id="E2E_Mobile_DeviceRequest_App"></a>

### App


```csharp
public string? App { get; init; }
```


The target's bundle id: the bundle id or package `app.open()` launches, when the config names one.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_DeviceRequest_AppPath_"></a>
<a id="E2E_Mobile_DeviceRequest_AppPath"></a>

### AppPath


```csharp
public string? AppPath { get; init; }
```


The build the engine would install, resolved to an absolute path, when the config names one. A provider that
installs it itself reports [InstalledApp](/api/E2E.Mobile/DeviceLease/#E2E_Mobile_DeviceLease_InstalledApp) on the lease and the engine skips its own install.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_DeviceRequest_Env_"></a>
<a id="E2E_Mobile_DeviceRequest_Env"></a>

### Env


```csharp
public required IReadOnlyDictionary<string, string?> Env { get; init; }
```


The run's environment: where a provider reads its token from.

**Value:** [IReadOnlyDictionary&lt;string, string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

<a id="E2E_Mobile_DeviceRequest_Log_"></a>
<a id="E2E_Mobile_DeviceRequest_Log"></a>

### Log


```csharp
public required Action<string> Log { get; init; }
```


Reports one line of progress to the run's reporter, such as a session URL to watch.

**Value:** [Action&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.action-1)

<a id="E2E_Mobile_DeviceRequest_Platform_"></a>
<a id="E2E_Mobile_DeviceRequest_Platform"></a>

### Platform


```csharp
public required MobilePlatform Platform { get; init; }
```


Platform the target's device must run.

**Value:** [MobilePlatform](/api/E2E.Mobile/MobilePlatform/)

<a id="E2E_Mobile_DeviceRequest_ProjectRoot_"></a>
<a id="E2E_Mobile_DeviceRequest_ProjectRoot"></a>

### ProjectRoot


```csharp
public required string ProjectRoot { get; init; }
```


The directory the config's relative paths resolve against.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_DeviceRequest_RunId_"></a>
<a id="E2E_Mobile_DeviceRequest_RunId"></a>

### RunId


```csharp
public required string RunId { get; init; }
```


The run id, for naming the session at the provider.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_DeviceRequest_Slot_"></a>
<a id="E2E_Mobile_DeviceRequest_Slot"></a>

### Slot


```csharp
public required int Slot { get; init; }
```


Worker slot the device serves, `0` to `Slots - 1`. [Slots](#E2E_Mobile_DeviceRequest_Slots) leases are acquired at once.

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Mobile_DeviceRequest_Slots_"></a>
<a id="E2E_Mobile_DeviceRequest_Slots"></a>

### Slots


```csharp
public required int Slots { get; init; }
```


Devices the run acquires for this target, in all.

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Mobile_DeviceRequest_TargetName_"></a>
<a id="E2E_Mobile_DeviceRequest_TargetName"></a>

### TargetName


```csharp
public required string TargetName { get; init; }
```


The target the device serves.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
