---
title: "SlotBinding"
description: "What one worker slot drives. An empty binding leaves every choice to the local daemon."
editUrl: false
prev: false
next: false
sidebar:
  label: "SlotBinding"
  hidden: true
---

<a id="E2E_Mobile_SlotBinding"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public sealed record SlotBinding : DeviceConnection, IEquatable<DeviceConnection>, IEquatable<SlotBinding>
```


What one worker slot drives. An empty binding leaves every choice to the local daemon.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [DeviceConnection](/api/E2E.Mobile/DeviceConnection/)

**Implements:** [IEquatable&lt;DeviceConnection&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [IEquatable&lt;SlotBinding&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/DeviceBindings.cs)

## Properties

<a id="E2E_Mobile_SlotBinding_Attached_"></a>
<a id="E2E_Mobile_SlotBinding_Attached"></a>

### Attached


```csharp
public bool Attached { get; init; }
```


Whether [Session](#E2E_Mobile_SlotBinding_Session) is one the user opened and the run attached to: the engine never boots under it or closes it. Upstream's `SlotBinding.attached`.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Mobile_SlotBinding_Device_"></a>
<a id="E2E_Mobile_SlotBinding_Device"></a>

### Device


```csharp
public string? Device { get; init; }
```


Device to select by name. Absent, [DeviceId](#E2E_Mobile_SlotBinding_DeviceId) selects one, or the daemon picks a booted one.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_SlotBinding_DeviceId_"></a>
<a id="E2E_Mobile_SlotBinding_DeviceId"></a>

### DeviceId


```csharp
public string? DeviceId { get; init; }
```


Device to select by the id agent-device lists it under: a simulator UDID or an Android serial.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_SlotBinding_InstalledApp_"></a>
<a id="E2E_Mobile_SlotBinding_InstalledApp"></a>

### InstalledApp


```csharp
public string? InstalledApp { get; init; }
```


App a provider already installed from `appPath`, so the worker installs nothing and opens this.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_SlotBinding_LeaseId_"></a>
<a id="E2E_Mobile_SlotBinding_LeaseId"></a>

### LeaseId


```csharp
public string? LeaseId { get; init; }
```


The id of the provider lease the slot rides, set only for a provider's lease.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_SlotBinding_Session_"></a>
<a id="E2E_Mobile_SlotBinding_Session"></a>

### Session


```csharp
public string? Session { get; init; }
```


The agent-device session the slot drives, when it is not one the engine names itself: the open session an attached target runs in.
Upstream's `SlotBinding.session`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
