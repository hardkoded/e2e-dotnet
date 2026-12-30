---
title: "MobileResource"
description: "What MobileEngine's Prepare hands one worker's Start (upstream's MobileResource, mobile/src/bindings.ts): the run and target the worker belongs to, the devic..."
editUrl: false
prev: false
next: false
sidebar:
  label: "MobileResource"
  hidden: true
---

<a id="E2E_Mobile_MobileResource"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public sealed record MobileResource : IEquatable<MobileResource>
```


What [MobileEngine](/api/E2E.Mobile/MobileEngine/)'s `Prepare` hands one worker's `Start` (upstream's `MobileResource`, `mobile/src/bindings.ts`): the run and
target the worker belongs to, the device and warmed session it drives, and the directory its storage receipts go in. The resource is the worker
data of a contract-v2 engine; nothing of it travels in the environment.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;MobileResource&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/DeviceBindings.cs)

## Properties

<a id="E2E_Mobile_MobileResource_Binding_"></a>
<a id="E2E_Mobile_MobileResource_Binding"></a>

### Binding


```csharp
public SlotBinding? Binding { get; init; }
```


The device, daemon, and client configuration this worker drives. Upstream's `MobileResource.binding`. Null for a worker started
without prepare's data, which acquires a free device of its own: the port hands worker data to every worker, while upstream's resource
is absent when nothing prepared it.

**Value:** [SlotBinding](/api/E2E.Mobile/SlotBinding/)

<a id="E2E_Mobile_MobileResource_HostId_"></a>
<a id="E2E_Mobile_MobileResource_HostId"></a>

### HostId


```csharp
public string? HostId { get; init; }
```


.NET-only: a token no other `launch()` host holds, which keeps two hosts of one target apart.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_MobileResource_ReceiptDir_"></a>
<a id="E2E_Mobile_MobileResource_ReceiptDir"></a>

### ReceiptDir


```csharp
public string? ReceiptDir { get; init; }
```


The directory this worker keeps its storage cleanup receipts in, shared by replacement workers even if their temporary directories differ.
Upstream's `MobileResource.receiptDir`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_MobileResource_RunId_"></a>
<a id="E2E_Mobile_MobileResource_RunId"></a>

### RunId


```csharp
public required string RunId { get; init; }
```


The run `Prepare` bound the devices for. Upstream's `MobileResource.runId`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_MobileResource_Session_"></a>
<a id="E2E_Mobile_MobileResource_Session"></a>

### Session


```csharp
public string? Session { get; init; }
```


The agent-device session to resume, named after the run and slot. Upstream's `MobileResource.session`. Null alongside a null
[Binding](#E2E_Mobile_MobileResource_Binding), where the pool names the session itself.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_MobileResource_TargetName_"></a>
<a id="E2E_Mobile_MobileResource_TargetName"></a>

### TargetName


```csharp
public required string TargetName { get; init; }
```


The target `Prepare` bound the devices for. Upstream's `MobileResource.targetName`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_MobileResource_WorkerSlot_"></a>
<a id="E2E_Mobile_MobileResource_WorkerSlot"></a>

### WorkerSlot


```csharp
public int WorkerSlot { get; init; }
```


.NET-only: the worker slot, the index of this worker's device among those `Prepare` bound.

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)
