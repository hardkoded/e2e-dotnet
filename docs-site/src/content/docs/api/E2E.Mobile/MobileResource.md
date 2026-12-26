---
title: "MobileResource"
description: "What MobileEngine's Prepare hands one worker's Start (upstream's MobileResource, mobile/src/bindings.ts): the run and target the worker belongs to, its slot,..."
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
target the worker belongs to, its slot, and the environment the pool's binding of the target travels in. .NET-only shape: upstream's worker data is the
slot's resource itself; this port's pool keeps its bindings behind `Variable`, so the worker data names them.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;MobileResource&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/DeviceBindings.cs)

## Properties

<a id="E2E_Mobile_MobileResource_Env_"></a>
<a id="E2E_Mobile_MobileResource_Env"></a>

### Env


```csharp
public IReadOnlyDictionary<string, string> Env { get; init; }
```


The variables `Prepare` left: the encoded bindings of the target, which the worker's start resolves its device from.

**Value:** [IReadOnlyDictionary&lt;string, string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

<a id="E2E_Mobile_MobileResource_HostId_"></a>
<a id="E2E_Mobile_MobileResource_HostId"></a>

### HostId


```csharp
public string? HostId { get; init; }
```


A token no other `launch()` host holds, which keeps two hosts of one target off each other's bindings.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_MobileResource_RunId_"></a>
<a id="E2E_Mobile_MobileResource_RunId"></a>

### RunId


```csharp
public required string RunId { get; init; }
```


The run `Prepare` bound the devices for.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_MobileResource_TargetName_"></a>
<a id="E2E_Mobile_MobileResource_TargetName"></a>

### TargetName


```csharp
public required string TargetName { get; init; }
```


The target `Prepare` bound the devices for.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_MobileResource_WorkerSlot_"></a>
<a id="E2E_Mobile_MobileResource_WorkerSlot"></a>

### WorkerSlot


```csharp
public int WorkerSlot { get; init; }
```


The worker slot, the index of this worker's device among those `Prepare` bound.

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)
