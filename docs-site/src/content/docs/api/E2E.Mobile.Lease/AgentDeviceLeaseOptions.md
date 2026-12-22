---
title: "AgentDeviceLeaseOptions"
description: "One service agent-device leases devices from."
editUrl: false
prev: false
next: false
sidebar:
  label: "AgentDeviceLeaseOptions"
  hidden: true
---

<a id="E2E_Mobile_Lease_AgentDeviceLeaseOptions"></a>

Namespace: [E2E.Mobile.Lease](/api/E2E.Mobile.Lease/)


```csharp
public sealed record AgentDeviceLeaseOptions : IEquatable<AgentDeviceLeaseOptions>
```


One service agent-device leases devices from.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;AgentDeviceLeaseOptions&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/Lease/AgentDeviceLeases.cs)

## Properties

<a id="E2E_Mobile_Lease_AgentDeviceLeaseOptions_Label_"></a>
<a id="E2E_Mobile_Lease_AgentDeviceLeaseOptions_Label"></a>

### Label


```csharp
public required string Label { get; init; }
```


The service's name in errors: `BrowserStack`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_Lease_AgentDeviceLeaseOptions_Provider_"></a>
<a id="E2E_Mobile_Lease_AgentDeviceLeaseOptions_Provider"></a>

### Provider


```csharp
public required string Provider { get; init; }
```


agent-device's name for the service, as the lease provider and tenant: `browserstack`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_Lease_AgentDeviceLeaseOptions_StateDir_"></a>
<a id="E2E_Mobile_Lease_AgentDeviceLeaseOptions_StateDir"></a>

### StateDir


```csharp
public string? StateDir { get; init; }
```


The state directory the run's leases share, as upstream's `cloudDevices({ stateDir })` names it: each lease's daemon keeps its
state in `<StateDir>/<runId>`. Unset, the lease gets its own temporary directory.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
