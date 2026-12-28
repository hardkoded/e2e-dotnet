---
title: "WebResource"
description: "What Prepare of the web engine hands one worker when a browser provider leases for it: the run, the target, the worker's slot, and the lease the slot attache..."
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


What `Prepare` of the web engine hands one worker when a browser provider leases for it: the run, the target, the worker's slot,
and the lease the slot attaches to. Upstream's `WebResource` (`provider.ts`), the worker data of
`Engine<T>` `Engine<WebResource>`.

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


What `Prepare` of the web engine hands one worker when a browser provider leases for it: the run, the target, the worker's slot,
and the lease the slot attaches to. Upstream's `WebResource` (`provider.ts`), the worker data of
`Engine<T>` `Engine<WebResource>`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `RunId` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The run the leases belong to. |
| `TargetName` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The target being run. |
| `Slot` | [int](https://learn.microsoft.com/dotnet/api/system.int32) | The worker's slot, `0` to `Slots` minus one. |
| `Slots` | [int](https://learn.microsoft.com/dotnet/api/system.int32) | Worker slots the run uses for the target, in all. |

## Properties

<a id="E2E_Engine_WebResource_Lease_"></a>
<a id="E2E_Engine_WebResource_Lease"></a>

### Lease


```csharp
public BrowserLease? Lease { get; init; }
```


The browser the worker attaches to, in [Worker](/api/E2E.Engine/BrowserProviderScope/#E2E_Engine_BrowserProviderScope_Worker) scope: the lease's declared fields only
([Id](/api/E2E.Engine/BrowserLease/#E2E_Engine_BrowserLease_Id), [CdpEndpoint](/api/E2E.Engine/BrowserLease/#E2E_Engine_BrowserLease_CdpEndpoint), [ReconnectEndpoint](/api/E2E.Engine/BrowserLease/#E2E_Engine_BrowserLease_ReconnectEndpoint), and the
.NET-only [Protocol](/api/E2E.Engine/BrowserLease/#E2E_Engine_BrowserLease_Protocol)). Null in [Attempt](/api/E2E.Engine/BrowserProviderScope/#E2E_Engine_BrowserProviderScope_Attempt) scope, whose leases are
acquired for each attempt, and when no provider leases browsers. Upstream's `WebResource.lease`.

**Value:** [BrowserLease](/api/E2E.Engine/BrowserLease/)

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
