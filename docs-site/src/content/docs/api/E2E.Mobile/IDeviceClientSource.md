---
title: "IDeviceClientSource"
description: "A provider whose devices are not driven through an agent-device daemon: it makes the IDeviceClient for each session itself. MobileEngineAdapter asks an Provi..."
editUrl: false
prev: false
next: false
sidebar:
  label: "IDeviceClientSource"
  hidden: true
---

<a id="E2E_Mobile_IDeviceClientSource"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public interface IDeviceClientSource
```


A provider whose devices are not driven through an agent-device daemon: it makes the [IDeviceClient](/api/E2E.Mobile/IDeviceClient/)
for each session itself. [MobileEngineAdapter](/api/E2E.Mobile/MobileEngineAdapter/) asks an [Provider](/api/E2E.Mobile/MobileOptions/#E2E_Mobile_MobileOptions_Provider) that implements
this for its clients, and builds the agent-device client for any other.

&lt;p&gt;
There is no upstream counterpart: upstream's provider always names an agent-device daemon.
&lt;/p&gt;

A worker may run in another process than the one that leased the device. It builds its engine from the same
options, so its provider object makes the client there. What the client needs to find the leased device travels
in [Client](/api/E2E.Mobile/DeviceConnection/#E2E_Mobile_DeviceConnection_Client), which is the [Client](/api/E2E.Mobile/DeviceLease/#E2E_Mobile_DeviceLease_Client) the provider returned.

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/IDeviceClientSource.cs)

## Methods

<a id="E2E_Mobile_IDeviceClientSource_CreateClient_"></a>
<a id="E2E_Mobile_IDeviceClientSource_CreateClient_System_String_E2E_Mobile_DeviceConnection_"></a>

### CreateClient(string, DeviceConnection?)


```csharp
IDeviceClient CreateClient(string session, DeviceConnection? connection)
```


The client for one session. `connection` is the slot's binding, or null for a device the pool did not bind.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `session` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `connection` | [DeviceConnection](/api/E2E.Mobile/DeviceConnection/) |  |

**Returns:** [IDeviceClient](/api/E2E.Mobile/IDeviceClient/)
