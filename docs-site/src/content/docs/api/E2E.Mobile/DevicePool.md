---
title: "DevicePool"
description: "The devices one target drives: one simulator or emulator per worker slot, each under its own agent-device session. A named device is a pool of one and a list..."
editUrl: false
prev: false
next: false
sidebar:
  label: "DevicePool"
  hidden: true
---

<a id="E2E_Mobile_DevicePool"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public sealed class DevicePool
```


The devices one target drives: one simulator or emulator per worker slot, each under its own agent-device
session. A named device is a pool of one and a list a pool of many. With no device the pool is every booted
device of the platform no other agent-device session holds, discovered in prepare. A [IDeviceProvider](/api/E2E.Mobile/IDeviceProvider/) leases one hosted device per slot
instead. Prepare binds one [SlotBinding](/api/E2E.Mobile/SlotBinding/) per slot, warms each once per run before any worker exists,
and hands the bindings to the workers through the run's environment.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/DevicePool.cs)

## Fields

<a id="E2E_Mobile_DevicePool_DeviceVariable"></a>

### DeviceVariable


```csharp
public const string DeviceVariable = "E2E_DEVICE"
```


The environment variable `e2e run --device` sets: the one local device a run drives. Upstream's `DEVICE_VARIABLE`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

## Properties

<a id="E2E_Mobile_DevicePool_DrivesLocalDevices_"></a>
<a id="E2E_Mobile_DevicePool_DrivesLocalDevices"></a>

### DrivesLocalDevices


```csharp
public bool DrivesLocalDevices { get; }
```


Whether the target's devices are on this machine's own daemon, as opposed to a provider's leases. Upstream's `drivesLocalDevices`.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Mobile_DevicePool_SelectsDevice_"></a>
<a id="E2E_Mobile_DevicePool_SelectsDevice"></a>

### SelectsDevice


```csharp
public bool SelectsDevice { get; }
```


Whether `e2e run --device` can name the device: a local pool can bind any device by name or id, and a provider's leases have none
to name. Upstream's `selectsDevice`.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Mobile_DevicePool_Size_"></a>
<a id="E2E_Mobile_DevicePool_Size"></a>

### Size


```csharp
public int? Size { get; }
```


Workers the engine serves per target, one per device: known up front for a configured pool, and null for a
discovered or leased one until prepare reports it.

**Value:** [int?](https://learn.microsoft.com/dotnet/api/system.int32)

## Methods

<a id="E2E_Mobile_DevicePool_Binding_"></a>
<a id="E2E_Mobile_DevicePool_Binding_E2E_Mobile_SessionOwner_System_Int32_System_Collections_Generic_IReadOnlyDictionary_System_String_System_String__"></a>

### `Binding(SessionOwner, int, IReadOnlyDictionary<string, string?>)`


```csharp
public SlotBinding? Binding(SessionOwner owner, int slot, IReadOnlyDictionary<string, string?> env)
```


What a worker slot drives, for a worker's start: what this process's prepare bound for the target, else what
prepare left in the environment, else the source's fallback for a run without prepare. With none, the choice
stays with the local daemon. A slot beyond the pool is a broken invariant.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `owner` | [SessionOwner](/api/E2E.Mobile/SessionOwner/) |  |
| `slot` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |
| `env` | [IReadOnlyDictionary&lt;string, string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2) |  |

**Returns:** [SlotBinding](/api/E2E.Mobile/SlotBinding/)

<a id="E2E_Mobile_DevicePool_DeviceSelectionFor_"></a>
<a id="E2E_Mobile_DevicePool_DeviceSelectionFor_E2E_Mobile_MobilePlatform_E2E_Mobile_SlotBinding_"></a>

### DeviceSelectionFor(MobilePlatform, SlotBinding?)


```csharp
public static DeviceSelection DeviceSelectionFor(MobilePlatform platform, SlotBinding? binding)
```


The selection agent-device commands take for a binding: an id the pool discovered goes under the platform's
id field (`udid` for a simulator, `serial` for an Android device), a configured string too when it
reads as a UDID or an emulator serial, and any other string is a device name.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `platform` | [MobilePlatform](/api/E2E.Mobile/MobilePlatform/) |  |
| `binding` | [SlotBinding](/api/E2E.Mobile/SlotBinding/) |  |

**Returns:** [DeviceSelection](/api/E2E.Mobile/DeviceSelection/)

<a id="E2E_Mobile_DevicePool_FinishAsync_"></a>
<a id="E2E_Mobile_DevicePool_FinishAsync_E2E_Mobile_MobileFinishInfo_System_Threading_CancellationToken_"></a>

### FinishAsync(MobileFinishInfo, CancellationToken)


```csharp
public Task FinishAsync(MobileFinishInfo info, CancellationToken cancellationToken)
```


Closes every session warm opened for the target and releases what the leases acquired. A worker closes its
own session when it ends, but a run that failed in prepare never had one, and an agent-device session outlives
the process: left open, the next run resumes it by name with the runner state that failed this one. The closes
are best-effort under the hook's budget and run beside the release, so a close that hangs or fails never keeps
a leased device billed. Upstream's `dispose` of `prepareLeased` and `prepareLocal`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `info` | [MobileFinishInfo](/api/E2E.Mobile/MobileFinishInfo/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Mobile_DevicePool_PrepareAsync_"></a>
<a id="E2E_Mobile_DevicePool_PrepareAsync_E2E_Mobile_MobilePrepareInfo_System_Threading_CancellationToken_"></a>

### PrepareAsync(MobilePrepareInfo, CancellationToken)


```csharp
public Task<MobilePrepareResult> PrepareAsync(MobilePrepareInfo info, CancellationToken cancellationToken)
```


Binds a device to every worker slot the run will use and warms each, once per run and outside every launch
budget, so a worker's start finds a booted device. The bindings are reported back as the target's worker cap
and left in the environment for the workers. A target nothing runs on binds nothing: a hosted session is
billed from the moment it starts.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `info` | [MobilePrepareInfo](/api/E2E.Mobile/MobilePrepareInfo/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;MobilePrepareResult&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Mobile_DevicePool_Session_"></a>
<a id="E2E_Mobile_DevicePool_Session_E2E_Mobile_SessionOwner_System_Int32_"></a>

### Session(SessionOwner, int)


```csharp
public string Session(SessionOwner owner, int slot)
```


The session of `owner`'s worker slot: `SessionFor` under the owner's run id, or the pool's own when the
owner names none (a worker started without a run).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `owner` | [SessionOwner](/api/E2E.Mobile/SessionOwner/) |  |
| `slot` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |

**Returns:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_DevicePool_SessionFor_"></a>
<a id="E2E_Mobile_DevicePool_SessionFor_System_String_System_Int32_System_String_"></a>

### SessionFor(string, int, string)


```csharp
public string SessionFor(string runId, int slot, string targetName)
```


The agent-device session worker slot `slot` of run `runId` drives on target
`targetName`: `<prefix>-h<host>-p<pid>-<runId>-t<target hash>-<slot>`, where
`<prefix>` is `session` or `e2e`. Every run and nested `launch()` has a run id of its own (even with the
`session` option set), two mobile targets of one run differ by the hash of their names, and the owner machine and pid let a
later run on that machine close sessions a killed process left behind. Upstream's `sessionFor`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `runId` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `slot` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |
| `targetName` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [string](https://learn.microsoft.com/dotnet/api/system.string)
