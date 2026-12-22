---
title: "MobilePrepareInfo"
description: "What PrepareAsync is given, once per run and target, before any worker exists."
editUrl: false
prev: false
next: false
sidebar:
  label: "MobilePrepareInfo"
  hidden: true
---

<a id="E2E_Mobile_MobilePrepareInfo"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public sealed record MobilePrepareInfo : IEquatable<MobilePrepareInfo>
```


What `PrepareAsync` is given, once per run and target, before any worker exists.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;MobilePrepareInfo&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/DevicePool.cs)

## Properties

<a id="E2E_Mobile_MobilePrepareInfo_App_"></a>
<a id="E2E_Mobile_MobilePrepareInfo_App"></a>

### App


```csharp
public required MobileAppDeclaration App { get; init; }
```


**Value:** [MobileAppDeclaration](/api/E2E.Mobile/MobileAppDeclaration/)

<a id="E2E_Mobile_MobilePrepareInfo_Device_"></a>
<a id="E2E_Mobile_MobilePrepareInfo_Device"></a>

### Device


```csharp
public string? Device { get; init; }
```


The local device [Overrides](#E2E_Mobile_MobilePrepareInfo_Overrides) names, resolved by [LaunchDevice(object)](https://learn.microsoft.com/dotnet/api/system.object). Null when none is named.
Upstream's `PoolPrepareInfo.device`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_MobilePrepareInfo_Env_"></a>
<a id="E2E_Mobile_MobilePrepareInfo_Env"></a>

### Env


```csharp
public required IReadOnlyDictionary<string, string?> Env { get; init; }
```


**Value:** [IReadOnlyDictionary&lt;string, string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

<a id="E2E_Mobile_MobilePrepareInfo_HostId_"></a>
<a id="E2E_Mobile_MobilePrepareInfo_HostId"></a>

### HostId


```csharp
public string? HostId { get; init; }
```


The `launch()` host preparing the target; the target is held by one host.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_MobilePrepareInfo_Log_"></a>
<a id="E2E_Mobile_MobilePrepareInfo_Log"></a>

### Log


```csharp
public required Action<string> Log { get; init; }
```


**Value:** [Action&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.action-1)

<a id="E2E_Mobile_MobilePrepareInfo_Overrides_"></a>
<a id="E2E_Mobile_MobilePrepareInfo_Overrides"></a>

### Overrides


```csharp
public object? Overrides { get; init; }
```


Engine-specific settings of the launch this prepare is for, as upstream's `EngineProvisionOptions.overrides`.
[Device](/api/E2E.Mobile/MobileLaunchOptions/#E2E_Mobile_MobileLaunchOptions_Device) names the one local device to bind.

**Value:** [object](https://learn.microsoft.com/dotnet/api/system.object)

<a id="E2E_Mobile_MobilePrepareInfo_ProjectRoot_"></a>
<a id="E2E_Mobile_MobilePrepareInfo_ProjectRoot"></a>

### ProjectRoot


```csharp
public required string ProjectRoot { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_MobilePrepareInfo_ReservedDevices_"></a>
<a id="E2E_Mobile_MobilePrepareInfo_ReservedDevices"></a>

### ReservedDevices


```csharp
public IReadOnlySet<string>? ReservedDevices { get; init; }
```


Local device ids reserved for other workers across all targets, as `Reservations` normalizes them.
Upstream's `PoolPrepareInfo.reservedDevices`.

**Value:** [IReadOnlySet&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlyset-1)

<a id="E2E_Mobile_MobilePrepareInfo_RunId_"></a>
<a id="E2E_Mobile_MobilePrepareInfo_RunId"></a>

### RunId


```csharp
public required string RunId { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_MobilePrepareInfo_Slots_"></a>
<a id="E2E_Mobile_MobilePrepareInfo_Slots"></a>

### Slots


```csharp
public required int Slots { get; init; }
```


Worker slots the run will use for this target.

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Mobile_MobilePrepareInfo_TargetName_"></a>
<a id="E2E_Mobile_MobilePrepareInfo_TargetName"></a>

### TargetName


```csharp
public required string TargetName { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
