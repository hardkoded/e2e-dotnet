---
title: "IDeviceProviderStorage"
description: "Optional storage hooks on an IDeviceProvider: reads, replaces, and clears an app's persisted storage on a leased device, in the worker process that drives th..."
editUrl: false
prev: false
next: false
sidebar:
  label: "IDeviceProviderStorage"
  hidden: true
---

<a id="E2E_Mobile_IDeviceProviderStorage"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public interface IDeviceProviderStorage
```


Optional storage hooks on an [IDeviceProvider](/api/E2E.Mobile/IDeviceProvider/): reads, replaces, and clears an app's persisted storage on a leased device, in
the worker process that drives the lease. Mirrors [EngineStorage](/api/E2E.Engine/EngineStorage/) (`Get`, `Set`) plus `Clear` for device reuse
across handles. Upstream's `DeviceProviderStorage`; its context's `signal` is the [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) each call takes.

&lt;ul&gt;&lt;li&gt;`SetAsync` must replace the app's persisted storage wholesale (never merge).&lt;/li&gt;&lt;li&gt;Treat [EngineStorageData](/api/E2E/EngineStorageData/) as credentials. Never persist, cache, log, or echo storage bytes in error messages or diagnostics.&lt;/li&gt;&lt;li&gt;Like `RecordAsync`, these hooks must not rely on in-memory state `AcquireAsync` kept in the runner process.&lt;/li&gt;&lt;/ul&gt;

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/DeviceProvider.cs)

## Methods

<a id="E2E_Mobile_IDeviceProviderStorage_ClearAsync_"></a>
<a id="E2E_Mobile_IDeviceProviderStorage_ClearAsync_E2E_Mobile_DeviceLease_E2E_Mobile_DeviceStorageContext_System_Threading_CancellationToken_"></a>

### ClearAsync(DeviceLease, DeviceStorageContext, CancellationToken)


```csharp
Task ClearAsync(DeviceLease lease, DeviceStorageContext context, CancellationToken cancellationToken)
```


Clears the app's persisted storage on `lease` so later handles start clean.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `lease` | [DeviceLease](/api/E2E.Mobile/DeviceLease/) |  |
| `context` | [DeviceStorageContext](/api/E2E.Mobile/DeviceStorageContext/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Mobile_IDeviceProviderStorage_GetAsync_"></a>
<a id="E2E_Mobile_IDeviceProviderStorage_GetAsync_E2E_Mobile_DeviceLease_E2E_Mobile_DeviceStorageContext_System_Threading_CancellationToken_"></a>

### GetAsync(DeviceLease, DeviceStorageContext, CancellationToken)


```csharp
Task<EngineStorageData> GetAsync(DeviceLease lease, DeviceStorageContext context, CancellationToken cancellationToken)
```


Reads the app's persisted storage on `lease`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `lease` | [DeviceLease](/api/E2E.Mobile/DeviceLease/) |  |
| `context` | [DeviceStorageContext](/api/E2E.Mobile/DeviceStorageContext/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;EngineStorageData&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Mobile_IDeviceProviderStorage_SetAsync_"></a>
<a id="E2E_Mobile_IDeviceProviderStorage_SetAsync_E2E_Mobile_DeviceLease_E2E_EngineStorageData_E2E_Mobile_DeviceStorageContext_System_Threading_CancellationToken_"></a>

### SetAsync(DeviceLease, EngineStorageData, DeviceStorageContext, CancellationToken)


```csharp
Task SetAsync(DeviceLease lease, EngineStorageData storage, DeviceStorageContext context, CancellationToken cancellationToken)
```


Replaces the app's whole persisted storage on `lease` with what `GetAsync` returned and leaves the app closed.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `lease` | [DeviceLease](/api/E2E.Mobile/DeviceLease/) |  |
| `storage` | [EngineStorageData](/api/E2E/EngineStorageData/) |  |
| `context` | [DeviceStorageContext](/api/E2E.Mobile/DeviceStorageContext/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)
