---
title: "AgentDeviceLeases"
description: "Leases from one service for a IDeviceProvider (upstream's agentDeviceLeases(), @e2e-dev/mobile/lease): one isolated agent-device daemon per lease, allocated..."
editUrl: false
prev: false
next: false
sidebar:
  label: "AgentDeviceLeases"
  hidden: true
---

<a id="E2E_Mobile_Lease_AgentDeviceLeases"></a>

Namespace: [E2E.Mobile.Lease](/api/E2E.Mobile.Lease/)


```csharp
public sealed class AgentDeviceLeases : IAgentDeviceLeases
```


Leases from one service for a [IDeviceProvider](/api/E2E.Mobile/IDeviceProvider/) (upstream's `agentDeviceLeases()`, `@e2e-dev/mobile/lease`):
one isolated agent-device daemon per lease, allocated with `retainOnClose` so closing the engine session keeps it, renewed
while held, and ended via RPC on release before stopping the daemon (falling back to daemon stop). The daemon the provider starts is the pinned release.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IAgentDeviceLeases](/api/E2E.Mobile.Lease/IAgentDeviceLeases/)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/Lease/AgentDeviceLeases.cs)

## Constructors

<a id="E2E_Mobile_Lease_AgentDeviceLeases__ctor_"></a>
<a id="E2E_Mobile_Lease_AgentDeviceLeases__ctor_E2E_Mobile_Lease_AgentDeviceLeaseOptions_"></a>

### AgentDeviceLeases(AgentDeviceLeaseOptions)


```csharp
public AgentDeviceLeases(AgentDeviceLeaseOptions options)
```


**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [AgentDeviceLeaseOptions](/api/E2E.Mobile.Lease/AgentDeviceLeaseOptions/) |  |

## Methods

<a id="E2E_Mobile_Lease_AgentDeviceLeases_AcquireAsync_"></a>
<a id="E2E_Mobile_Lease_AgentDeviceLeases_AcquireAsync_E2E_Mobile_DeviceRequest_E2E_Mobile_Lease_AgentDeviceLeaseRequest_System_Threading_CancellationToken_"></a>

### AcquireAsync(DeviceRequest, AgentDeviceLeaseRequest, CancellationToken)


```csharp
public Task<DeviceLease> AcquireAsync(DeviceRequest request, AgentDeviceLeaseRequest lease, CancellationToken cancellationToken)
```


**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `request` | [DeviceRequest](/api/E2E.Mobile/DeviceRequest/) |  |
| `lease` | [AgentDeviceLeaseRequest](/api/E2E.Mobile.Lease/AgentDeviceLeaseRequest/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;DeviceLease&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Mobile_Lease_AgentDeviceLeases_InstallLeasedAppAsync_"></a>
<a id="E2E_Mobile_Lease_AgentDeviceLeases_InstallLeasedAppAsync_E2E_Mobile_DeviceClientFactory_E2E_Mobile_DeviceRequest_E2E_Mobile_DeviceLease_System_Threading_CancellationToken_"></a>

### InstallLeasedAppAsync(DeviceClientFactory, DeviceRequest, DeviceLease, CancellationToken)


```csharp
public static Task<DeviceLease> InstallLeasedAppAsync(DeviceClientFactory connect, DeviceRequest request, DeviceLease lease, CancellationToken cancellationToken)
```


Installs the request's `AppPath` on a leased device through the lease's own daemon, and resolves to the lease with the app as
[InstalledApp](/api/E2E.Mobile/DeviceLease/#E2E_Mobile_DeviceLease_InstalledApp); without an `AppPath`, to the lease as it is (upstream's `installLeasedApp`). For a
service whose devices start without the build: each lease uploads it. The install runs in a session of its own, closed before the
worker opens its session on the device. A lease whose install throws is still the caller's to release.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `connect` | [DeviceClientFactory](/api/E2E.Mobile/DeviceClientFactory/) |  |
| `request` | [DeviceRequest](/api/E2E.Mobile/DeviceRequest/) |  |
| `lease` | [DeviceLease](/api/E2E.Mobile/DeviceLease/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;DeviceLease&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Mobile_Lease_AgentDeviceLeases_ReleaseAsync_"></a>
<a id="E2E_Mobile_Lease_AgentDeviceLeases_ReleaseAsync_E2E_Mobile_DeviceLease_E2E_Mobile_DeviceReleaseContext_System_Threading_CancellationToken_"></a>

### ReleaseAsync(DeviceLease, DeviceReleaseContext, CancellationToken)


```csharp
public Task ReleaseAsync(DeviceLease lease, DeviceReleaseContext context, CancellationToken cancellationToken)
```


Releases the lease via its daemon when running, stops the daemon, and throws unless agent-device confirms it ended the lease's
session. `context` is the
release context the provider was handed (upstream's `release(lease, releaseContext)`): the lease needs only its own scope.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `lease` | [DeviceLease](/api/E2E.Mobile/DeviceLease/) |  |
| `context` | [DeviceReleaseContext](/api/E2E.Mobile/DeviceReleaseContext/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)
