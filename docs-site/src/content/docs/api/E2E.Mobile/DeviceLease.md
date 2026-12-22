---
title: "DeviceLease"
description: "One leased device, as AcquireAsync returns it and ReleaseAsync gets it back. A provider may derive from it and keep further fields: release gets that same ob..."
editUrl: false
prev: false
next: false
sidebar:
  label: "DeviceLease"
  hidden: true
---

<a id="E2E_Mobile_DeviceLease"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public class DeviceLease
```


One leased device, as `AcquireAsync` returns it and
`ReleaseAsync` gets it back. A provider may derive from it and keep further fields:
release gets that same object, while only the declared fields travel to the worker.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/DeviceProvider.cs)

## Properties

<a id="E2E_Mobile_DeviceLease_Client_"></a>
<a id="E2E_Mobile_DeviceLease_Client"></a>

### Client


```csharp
public JsonObject? Client { get; init; }
```


agent-device client configuration the worker's client is created with. JSON data only. `session`,
`daemonBaseUrl`, `daemonAuthToken`, and `daemonTransport` are refused: the engine and
[Daemon](#E2E_Mobile_DeviceLease_Daemon) own those.

**Value:** [JsonObject](https://learn.microsoft.com/dotnet/api/system.text.json.nodes.jsonobject)

<a id="E2E_Mobile_DeviceLease_Daemon_"></a>
<a id="E2E_Mobile_DeviceLease_Daemon"></a>

### Daemon


```csharp
public DeviceDaemon? Daemon { get; init; }
```


The agent-device daemon the worker connects to instead of its local one. A lease names a daemon, client configuration, or both.

**Value:** [DeviceDaemon](/api/E2E.Mobile/DeviceDaemon/)

<a id="E2E_Mobile_DeviceLease_Device_"></a>
<a id="E2E_Mobile_DeviceLease_Device"></a>

### Device


```csharp
public string? Device { get; init; }
```


Device to select inside that daemon by name, when it hosts more than one.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_DeviceLease_DeviceId_"></a>
<a id="E2E_Mobile_DeviceLease_DeviceId"></a>

### DeviceId


```csharp
public string? DeviceId { get; init; }
```


Device to select inside that daemon by the id agent-device lists it under: a simulator UDID or an Android serial.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_DeviceLease_Id_"></a>
<a id="E2E_Mobile_DeviceLease_Id"></a>

### Id


```csharp
public string Id { get; init; }
```


The provider's handle on the lease (a session id), named in progress lines and handed back to release.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_DeviceLease_InstalledApp_"></a>
<a id="E2E_Mobile_DeviceLease_InstalledApp"></a>

### InstalledApp


```csharp
public string? InstalledApp { get; init; }
```


Bundle id or package of the app the provider installed from the request's [AppPath](/api/E2E.Mobile/DeviceRequest/#E2E_Mobile_DeviceRequest_AppPath),
and only then. A lease reporting one for a request without `AppPath` fails the run.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
