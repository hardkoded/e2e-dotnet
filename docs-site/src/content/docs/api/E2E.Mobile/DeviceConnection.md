---
title: "DeviceConnection"
description: "How a worker's agent-device client reaches its device: which daemon, and with what configuration."
editUrl: false
prev: false
next: false
sidebar:
  label: "DeviceConnection"
  hidden: true
---

<a id="E2E_Mobile_DeviceConnection"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public record DeviceConnection : IEquatable<DeviceConnection>
```


How a worker's agent-device client reaches its device: which daemon, and with what configuration.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;DeviceConnection&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

**Derived:** [SlotBinding](/api/E2E.Mobile/SlotBinding/)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/DeviceBindings.cs)

## Properties

<a id="E2E_Mobile_DeviceConnection_Client_"></a>
<a id="E2E_Mobile_DeviceConnection_Client"></a>

### Client


```csharp
public JsonObject? Client { get; init; }
```


Client configuration for that daemon: the lease scope a daemon resolves a hosted device by
(`tenant`, `runId`, `leaseId`, `leaseBackend`, `leaseProvider`, `deviceKey`,
`clientId`; every one the lease has must be here, as the daemon reads none from elsewhere), the
`stateDir` of a daemon other than the default one, provider options. JSON data only, since it travels
to the worker through the environment. `session`, `daemonBaseUrl`, `daemonAuthToken`, and
`daemonTransport`, `coordinateUnit`, and `coordinateDensity` (the coordinates follow
[Coordinates](/api/E2E.Mobile/MobileOptions/#E2E_Mobile_MobileOptions_Coordinates)) are not part of it.

**Value:** [JsonObject](https://learn.microsoft.com/dotnet/api/system.text.json.nodes.jsonobject)

<a id="E2E_Mobile_DeviceConnection_Daemon_"></a>
<a id="E2E_Mobile_DeviceConnection_Daemon"></a>

### Daemon


```csharp
public DeviceDaemon? Daemon { get; init; }
```


The agent-device daemon to connect to. Absent, the local one.

**Value:** [DeviceDaemon](/api/E2E.Mobile/DeviceDaemon/)
