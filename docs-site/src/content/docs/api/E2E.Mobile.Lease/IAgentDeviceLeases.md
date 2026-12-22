---
title: "IAgentDeviceLeases"
description: "AcquireAsync and ReleaseAsync of a IDeviceProvider backed by agent-device leases (upstream's AgentDeviceLeases type; the I prefix is C# casing)."
editUrl: false
prev: false
next: false
sidebar:
  label: "IAgentDeviceLeases"
  hidden: true
---

<a id="E2E_Mobile_Lease_IAgentDeviceLeases"></a>

Namespace: [E2E.Mobile.Lease](/api/E2E.Mobile.Lease/)


```csharp
public interface IAgentDeviceLeases
```


`AcquireAsync` and `ReleaseAsync` of a [IDeviceProvider](/api/E2E.Mobile/IDeviceProvider/) backed by agent-device leases (upstream's
`AgentDeviceLeases` type; the `I` prefix is C# casing).

**Derived:** [AgentDeviceLeases](/api/E2E.Mobile.Lease/AgentDeviceLeases/)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/Lease/AgentDeviceLeases.cs)

## Methods

<a id="E2E_Mobile_Lease_IAgentDeviceLeases_AcquireAsync_"></a>
<a id="E2E_Mobile_Lease_IAgentDeviceLeases_AcquireAsync_E2E_Mobile_DeviceRequest_E2E_Mobile_Lease_AgentDeviceLeaseRequest_System_Threading_CancellationToken_"></a>

### AcquireAsync(DeviceRequest, AgentDeviceLeaseRequest, CancellationToken)


```csharp
Task<DeviceLease> AcquireAsync(DeviceRequest request, AgentDeviceLeaseRequest lease, CancellationToken cancellationToken)
```


**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `request` | [DeviceRequest](/api/E2E.Mobile/DeviceRequest/) |  |
| `lease` | [AgentDeviceLeaseRequest](/api/E2E.Mobile.Lease/AgentDeviceLeaseRequest/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;DeviceLease&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Mobile_Lease_IAgentDeviceLeases_ReleaseAsync_"></a>
<a id="E2E_Mobile_Lease_IAgentDeviceLeases_ReleaseAsync_E2E_Mobile_DeviceLease_E2E_Mobile_DeviceReleaseContext_System_Threading_CancellationToken_"></a>

### ReleaseAsync(DeviceLease, DeviceReleaseContext, CancellationToken)


```csharp
Task ReleaseAsync(DeviceLease lease, DeviceReleaseContext context, CancellationToken cancellationToken)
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
