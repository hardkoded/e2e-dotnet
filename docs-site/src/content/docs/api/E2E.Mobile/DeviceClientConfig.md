---
title: "DeviceClientConfig"
description: "What the engine hands to a client: the session, and where and how to reach the daemon."
editUrl: false
prev: false
next: false
sidebar:
  label: "DeviceClientConfig"
  hidden: true
---

<a id="E2E_Mobile_DeviceClientConfig"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public sealed record DeviceClientConfig : IEquatable<DeviceClientConfig>
```


What the engine hands to a client: the session, and where and how to reach the daemon.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;DeviceClientConfig&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/AgentDeviceDaemon.cs)

## Properties

<a id="E2E_Mobile_DeviceClientConfig_CoordinateUnit_"></a>
<a id="E2E_Mobile_DeviceClientConfig_CoordinateUnit"></a>

### CoordinateUnit


```csharp
public string? CoordinateUnit { get; init; }
```


`dp` to have the daemon answer in density-independent pixels (Android), sent in every command's `meta`; null leaves the unit
unset, so agent-device keeps its own. Upstream's `coordinateUnit` client setting.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_DeviceClientConfig_DaemonAuthToken_"></a>
<a id="E2E_Mobile_DeviceClientConfig_DaemonAuthToken"></a>

### DaemonAuthToken


```csharp
public string? DaemonAuthToken { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_DeviceClientConfig_DaemonBaseUrl_"></a>
<a id="E2E_Mobile_DeviceClientConfig_DaemonBaseUrl"></a>

### DaemonBaseUrl


```csharp
public string? DaemonBaseUrl { get; init; }
```


The daemon's base URL. Empty is the local daemon, forced by a lease's own `stateDir`. Null leaves the choice to the client's defaults.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_DeviceClientConfig_DaemonLifecycle_"></a>
<a id="E2E_Mobile_DeviceClientConfig_DaemonLifecycle"></a>

### DaemonLifecycle


```csharp
public string? DaemonLifecycle { get; init; }
```


`attach` to reach only a daemon already running in the state directory, never start one.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_DeviceClientConfig_DaemonTransport_"></a>
<a id="E2E_Mobile_DeviceClientConfig_DaemonTransport"></a>

### DaemonTransport


```csharp
public string? DaemonTransport { get; init; }
```


The transport to the local daemon, `auto` when a lease's local daemon must not inherit a remote one.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_DeviceClientConfig_Session_"></a>
<a id="E2E_Mobile_DeviceClientConfig_Session"></a>

### Session


```csharp
public required string Session { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_DeviceClientConfig_Settings_"></a>
<a id="E2E_Mobile_DeviceClientConfig_Settings"></a>

### Settings


```csharp
public JsonObject Settings { get; init; }
```


The lease's client configuration, as it arrived.

**Value:** [JsonObject](https://learn.microsoft.com/dotnet/api/system.text.json.nodes.jsonobject)

## Methods

<a id="E2E_Mobile_DeviceClientConfig_Connect_"></a>
<a id="E2E_Mobile_DeviceClientConfig_Connect"></a>

### Connect()


```csharp
public IDeviceClient Connect()
```


The client for this configuration: a remote daemon at its base URL (or `AGENT_DEVICE_DAEMON_BASE_URL` when
the connection pins no other), else the local daemon in the state directory (or `AGENT_DEVICE_STATE_DIR`).

**Returns:** [IDeviceClient](/api/E2E.Mobile/IDeviceClient/)

<a id="E2E_Mobile_DeviceClientConfig_For_"></a>
<a id="E2E_Mobile_DeviceClientConfig_For_System_String_E2E_Mobile_DeviceConnection_System_String_"></a>

### For(string, DeviceConnection?, string?)


```csharp
public static DeviceClientConfig For(string session, DeviceConnection? connection, string? coordinateUnit = null)
```


The configuration for one session. A provider's local daemon (a lease with a `stateDir` and no daemon)
must not inherit the user's remote-daemon connection, so it is pinned local.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `session` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `connection` | [DeviceConnection](/api/E2E.Mobile/DeviceConnection/) |  |
| `coordinateUnit` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [DeviceClientConfig](./)
