---
title: "AgentDeviceLeaseRequest"
description: "What one AcquireAsync allocates."
editUrl: false
prev: false
next: false
sidebar:
  label: "AgentDeviceLeaseRequest"
  hidden: true
---

<a id="E2E_Mobile_Lease_AgentDeviceLeaseRequest"></a>

Namespace: [E2E.Mobile.Lease](/api/E2E.Mobile.Lease/)


```csharp
public sealed record AgentDeviceLeaseRequest : IEquatable<AgentDeviceLeaseRequest>
```


What one `AcquireAsync` allocates.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;AgentDeviceLeaseRequest&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/Lease/AgentDeviceLeases.cs)

## Properties

<a id="E2E_Mobile_Lease_AgentDeviceLeaseRequest_Env_"></a>
<a id="E2E_Mobile_Lease_AgentDeviceLeaseRequest_Env"></a>

### Env


```csharp
public required IReadOnlyDictionary<string, string> Env { get; init; }
```


Set on the daemon's environment over the run's: the service's credentials.

**Value:** [IReadOnlyDictionary&lt;string, string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

<a id="E2E_Mobile_Lease_AgentDeviceLeaseRequest_InstallAppPath_"></a>
<a id="E2E_Mobile_Lease_AgentDeviceLeaseRequest_InstallAppPath"></a>

### InstallAppPath


```csharp
public bool InstallAppPath { get; init; }
```


Installs the request's [AppPath](/api/E2E.Mobile/DeviceRequest/#E2E_Mobile_DeviceRequest_AppPath), when it has one, through the lease's own daemon once the lease is
granted, and reports the app as [InstalledApp](/api/E2E.Mobile/DeviceLease/#E2E_Mobile_DeviceLease_InstalledApp): for a service whose devices start without the build and
take it from the daemon afterwards. Each lease uploads the build itself.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Mobile_Lease_AgentDeviceLeaseRequest_PrepareHome_"></a>
<a id="E2E_Mobile_Lease_AgentDeviceLeaseRequest_PrepareHome"></a>

### PrepareHome


```csharp
public Func<string, CancellationToken, Task>? PrepareHome { get; init; }
```


Runs on the daemon's empty agent-device home before it starts, to install a plugin there.

**Value:** [Func&lt;string, CancellationToken, Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-3)

<a id="E2E_Mobile_Lease_AgentDeviceLeaseRequest_Selectors_"></a>
<a id="E2E_Mobile_Lease_AgentDeviceLeaseRequest_Selectors"></a>

### Selectors


```csharp
public required LeaseSelectors Selectors { get; init; }
```


Allocated with the lease. All but [Device](/api/E2E.Mobile.Lease/LeaseSelectors/#E2E_Mobile_Lease_LeaseSelectors_Device) are also put on its [Client](/api/E2E.Mobile/DeviceLease/#E2E_Mobile_DeviceLease_Client), so the
worker's session matches it; the lease scope already picks the one device the daemon holds, which a plugin may list under its own
name.

**Value:** [LeaseSelectors](/api/E2E.Mobile.Lease/LeaseSelectors/)

<a id="E2E_Mobile_Lease_AgentDeviceLeaseRequest_Summary_"></a>
<a id="E2E_Mobile_Lease_AgentDeviceLeaseRequest_Summary"></a>

### Summary


```csharp
public required string Summary { get; init; }
```


What the progress line names once the lease is granted, after `lease <id>: `.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
