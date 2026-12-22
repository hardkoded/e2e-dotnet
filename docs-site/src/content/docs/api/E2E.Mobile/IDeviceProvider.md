---
title: "IDeviceProvider"
description: "The seam a hosted device service plugs into: a provider leases one device per worker slot for the run and hands back the agent-device daemon that drives it...."
editUrl: false
prev: false
next: false
sidebar:
  label: "IDeviceProvider"
  hidden: true
---

<a id="E2E_Mobile_IDeviceProvider"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public interface IDeviceProvider
```


The seam a hosted device service plugs into: a provider leases one device per worker slot for the run and
hands back the agent-device daemon that drives it. The engine acquires in prepare, drives each lease from its
worker, and releases in finish, on every exit path. Nothing here knows any vendor.

&lt;p&gt;
A provider whose service records its devices records an attempt's video in place of agent-device, from the worker
that drives the lease: see `RecordAsync`.
&lt;/p&gt;

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/DeviceProvider.cs)

## Properties

<a id="E2E_Mobile_IDeviceProvider_AttachesToRunningApp_"></a>
<a id="E2E_Mobile_IDeviceProvider_AttachesToRunningApp"></a>

### AttachesToRunningApp


```csharp
bool AttachesToRunningApp { get; }
```


True when the provider's agent runs inside the app under test, so the app cannot be relaunched and an `app.open()` attaches
to the app already running. .NET-only: upstream has no such provider.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Mobile_IDeviceProvider_Name_"></a>
<a id="E2E_Mobile_IDeviceProvider_Name"></a>

### Name


```csharp
string Name { get; }
```


Label in progress lines and error messages.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_IDeviceProvider_Storage_"></a>
<a id="E2E_Mobile_IDeviceProvider_Storage"></a>

### Storage


```csharp
IDeviceProviderStorage? Storage { get; }
```


Optional storage hooks for leased devices: reads, replaces, and clears persisted app storage in the worker process that drives the
lease. Upstream's optional `storage`, which a provider leaves out to declare none; the port's default answers null. A provider
with storage must revoke the lease's access, then wipe app data before reuse, even if worker cleanup failed or is still in flight
(upstream's note on `release`).

**Value:** [IDeviceProviderStorage](/api/E2E.Mobile/IDeviceProviderStorage/)

## Methods

<a id="E2E_Mobile_IDeviceProvider_AcquireAsync_"></a>
<a id="E2E_Mobile_IDeviceProvider_AcquireAsync_E2E_Mobile_DeviceRequest_System_Threading_CancellationToken_"></a>

### AcquireAsync(DeviceRequest, CancellationToken)


```csharp
Task<DeviceLease> AcquireAsync(DeviceRequest request, CancellationToken cancellationToken)
```


Leases one device for `request`. `cancellationToken` aborts on interrupt, or once another slot's
`AcquireAsync` failed; acquiring has no budget of its own. Upstream's `acquire` with its `signal`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `request` | [DeviceRequest](/api/E2E.Mobile/DeviceRequest/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;DeviceLease&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Mobile_IDeviceProvider_RecordAsync_"></a>
<a id="E2E_Mobile_IDeviceProvider_RecordAsync_E2E_Mobile_DeviceLease_E2E_Mobile_ProviderRecordContext_System_Threading_CancellationToken_"></a>

### RecordAsync(DeviceLease, ProviderRecordContext, CancellationToken)


```csharp
Task<ProviderRecording?> RecordAsync(DeviceLease lease, ProviderRecordContext context, CancellationToken cancellationToken)
```


Records the leased device for an attempt that records video, in place of the engine's agent-device screen recording: the
service's own recording of the device, called from the worker when the attempt starts its video. A provider that cannot record
its devices answers with null, and the engine records with agent-device. `lease` is the lease as it traveled
to the worker: its [Id](/api/E2E.Mobile/DeviceLease/#E2E_Mobile_DeviceLease_Id) and the other fields declared on [DeviceLease](/api/E2E.Mobile/DeviceLease/), never what else the
provider kept on the object `AcquireAsync` returned. A [ProviderRecording](/api/E2E.Mobile/ProviderRecording/)'s stop writes a file into the
directory it is given, or names a recording the service keeps by URL. Upstream's optional `record`, which a provider leaves out
to record nothing; the port's default answers null, as `RecordAsync` does. Upstream's context carries the
attempt's `signal`; the port passes it as `cancellationToken`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `lease` | [DeviceLease](/api/E2E.Mobile/DeviceLease/) |  |
| `context` | [ProviderRecordContext](/api/E2E.Mobile/ProviderRecordContext/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;ProviderRecording&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Mobile_IDeviceProvider_ReleaseAsync_"></a>
<a id="E2E_Mobile_IDeviceProvider_ReleaseAsync_E2E_Mobile_DeviceLease_E2E_Mobile_DeviceReleaseContext_System_Threading_CancellationToken_"></a>

### ReleaseAsync(DeviceLease, DeviceReleaseContext, CancellationToken)


```csharp
Task ReleaseAsync(DeviceLease lease, DeviceReleaseContext context, CancellationToken cancellationToken)
```


**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `lease` | [DeviceLease](/api/E2E.Mobile/DeviceLease/) |  |
| `context` | [DeviceReleaseContext](/api/E2E.Mobile/DeviceReleaseContext/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)
