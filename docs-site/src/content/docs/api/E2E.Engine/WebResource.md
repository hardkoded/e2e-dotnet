---
title: "WebResource"
description: "What Prepare of the web engine hands one worker when a browser provider leases for it: the run, the target, and the worker's slot. Upstream's WebResource (pr..."
editUrl: false
prev: false
next: false
sidebar:
  label: "WebResource"
  hidden: true
---

<a id="E2E_Engine_WebResource"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record WebResource : IEquatable<WebResource>
```


What `Prepare` of the web engine hands one worker when a browser provider leases for it: the run, the target, and the worker's slot.
Upstream's `WebResource` (`provider.ts`), the worker data of `Engine<T>` `Engine<WebResource>`.
.NET-only: upstream's `WebResource` has a public `lease` field; here the provider lease travels in the internal `Env`
hand-off, the way the in-tree [IEngine](/api/E2E.Engine/IEngine/) path hands it to a worker.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;WebResource&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/BrowserProvider.cs)

## Constructors

<a id="E2E_Engine_WebResource__ctor_"></a>
<a id="E2E_Engine_WebResource__ctor_System_String_System_String_System_Int32_System_Int32_"></a>

### WebResource(string, string, int, int)


```csharp
public WebResource(string RunId, string TargetName, int Slot, int Slots)
```


What `Prepare` of the web engine hands one worker when a browser provider leases for it: the run, the target, and the worker's slot.
Upstream's `WebResource` (`provider.ts`), the worker data of `Engine<T>` `Engine<WebResource>`.
.NET-only: upstream's `WebResource` has a public `lease` field; here the provider lease travels in the internal `Env`
hand-off, the way the in-tree [IEngine](/api/E2E.Engine/IEngine/) path hands it to a worker.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `RunId` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The run the leases belong to. |
| `TargetName` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The target being run. |
| `Slot` | [int](https://learn.microsoft.com/dotnet/api/system.int32) | The worker's slot, `0` to `Slots` minus one. |
| `Slots` | [int](https://learn.microsoft.com/dotnet/api/system.int32) | Worker slots the run uses for the target, in all. |

## Properties

<a id="E2E_Engine_WebResource_RunId_"></a>
<a id="E2E_Engine_WebResource_RunId"></a>

### RunId


```csharp
public string RunId { get; init; }
```


The run the leases belong to.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_WebResource_Slot_"></a>
<a id="E2E_Engine_WebResource_Slot"></a>

### Slot


```csharp
public int Slot { get; init; }
```


The worker's slot, `0` to `Slots` minus one.

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Engine_WebResource_Slots_"></a>
<a id="E2E_Engine_WebResource_Slots"></a>

### Slots


```csharp
public int Slots { get; init; }
```


Worker slots the run uses for the target, in all.

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Engine_WebResource_TargetName_"></a>
<a id="E2E_Engine_WebResource_TargetName"></a>

### TargetName


```csharp
public string TargetName { get; init; }
```


The target being run.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
