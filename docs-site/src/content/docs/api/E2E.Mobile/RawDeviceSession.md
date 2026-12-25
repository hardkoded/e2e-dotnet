---
title: "RawDeviceSession"
description: "The raw driver session behind device; see UnstableRaw. Upstream's MobileSurface interface (device.ts). .NET-only name: the port's MobileSurface is the surfac..."
editUrl: false
prev: false
next: false
sidebar:
  label: "RawDeviceSession"
  hidden: true
---

<a id="E2E_Mobile_RawDeviceSession"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public sealed class RawDeviceSession
```


The raw driver session behind `device`; see [UnstableRaw](/api/E2E.Mobile/Device/#E2E_Mobile_Device_UnstableRaw). Upstream's `MobileSurface` interface
(`device.ts`). .NET-only name: the port's `MobileSurface` is the surface (upstream's `AgentDeviceSurface`), so the
interface cannot take its name.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/Device.cs)

## Properties

<a id="E2E_Mobile_RawDeviceSession_Client_"></a>
<a id="E2E_Mobile_RawDeviceSession_Client"></a>

### Client


```csharp
public IDeviceClient Client { get; }
```


The raw driver client, bound to this session. `INVALID_STATE` once the worker disposed the session.

**Value:** [IDeviceClient](/api/E2E.Mobile/IDeviceClient/)

<a id="E2E_Mobile_RawDeviceSession_DeviceId_"></a>
<a id="E2E_Mobile_RawDeviceSession_DeviceId"></a>

### DeviceId


```csharp
public string DeviceId { get; }
```


The device id: a simulator UDID or an Android serial.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_RawDeviceSession_DeviceName_"></a>
<a id="E2E_Mobile_RawDeviceSession_DeviceName"></a>

### DeviceName


```csharp
public string DeviceName { get; }
```


The device's name.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_RawDeviceSession_Platform_"></a>
<a id="E2E_Mobile_RawDeviceSession_Platform"></a>

### Platform


```csharp
public MobilePlatform Platform { get; }
```


The platform the target drives.

**Value:** [MobilePlatform](/api/E2E.Mobile/MobilePlatform/)

<a id="E2E_Mobile_RawDeviceSession_Selection_"></a>
<a id="E2E_Mobile_RawDeviceSession_Selection"></a>

### Selection


```csharp
public DeviceSelection Selection { get; }
```


The device selection the engine passes commands; `ToArgs` it into a call that can run before `app.open()`.

**Value:** [DeviceSelection](/api/E2E.Mobile/DeviceSelection/)

<a id="E2E_Mobile_RawDeviceSession_Session_"></a>
<a id="E2E_Mobile_RawDeviceSession_Session"></a>

### Session


```csharp
public string Session { get; }
```


The raw driver session name: `e2e-<target>-<worker slot>` (`e2e-<target>-<hostId>-<worker slot>` for a `Launch.LaunchAsync` host), or `<session>-<worker slot>` with the `Session` option.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
