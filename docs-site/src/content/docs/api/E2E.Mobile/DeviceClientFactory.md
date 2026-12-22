---
title: "DeviceClientFactory"
description: "Mints the client for one session, with the daemon and configuration a lease supplied, else against the local daemon."
editUrl: false
prev: false
next: false
sidebar:
  label: "DeviceClientFactory"
  hidden: true
---

<a id="E2E_Mobile_DeviceClientFactory"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public delegate IDeviceClient DeviceClientFactory(string session, DeviceConnection? connection)
```


Mints the client for one session, with the daemon and configuration a lease supplied, else against the local daemon.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `session` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `connection` | [DeviceConnection](/api/E2E.Mobile/DeviceConnection/) |  |

**Returns:** [IDeviceClient](/api/E2E.Mobile/IDeviceClient/)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/IDeviceClient.cs)
