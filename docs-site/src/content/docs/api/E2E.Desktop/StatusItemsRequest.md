---
title: "StatusItemsRequest"
description: "The options of StatusItemsAsync(StatusItemsRequest). OffscreenItems reads the items of a long list in an open menu or popover that are out of view too, as Sn..."
editUrl: false
prev: false
next: false
sidebar:
  label: "StatusItemsRequest"
  hidden: true
---

<a id="E2E_Desktop_StatusItemsRequest"></a>

Namespace: [E2E.Desktop](/api/E2E.Desktop/)


```csharp
public sealed record StatusItemsRequest : IEquatable<StatusItemsRequest>
```


The options of [StatusItemsAsync(StatusItemsRequest)](/api/E2E.Desktop/IDesktopDriver/#E2E_Desktop_IDesktopDriver_StatusItemsAsync_E2E_Desktop_StatusItemsRequest_). `OffscreenItems` reads the items of a long list in an open menu or popover
that are out of view too, as [SnapshotRequest](/api/E2E.Desktop/SnapshotRequest/) does for a window; without it they are left out and counted (`Elided`).
Upstream's `StatusItemsOptions`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;StatusItemsRequest&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/DesktopDriver.cs)

## Constructors

<a id="E2E_Desktop_StatusItemsRequest__ctor_"></a>
<a id="E2E_Desktop_StatusItemsRequest__ctor_System_Int32_System_Int32_System_Boolean_System_Boolean_System_Int32_"></a>

### StatusItemsRequest(int, int, bool, bool, int)


```csharp
public StatusItemsRequest(int Pid, int MaxDepth, bool Interactive, bool OffscreenItems, int TimeoutMs)
```


The options of [StatusItemsAsync(StatusItemsRequest)](/api/E2E.Desktop/IDesktopDriver/#E2E_Desktop_IDesktopDriver_StatusItemsAsync_E2E_Desktop_StatusItemsRequest_). `OffscreenItems` reads the items of a long list in an open menu or popover
that are out of view too, as [SnapshotRequest](/api/E2E.Desktop/SnapshotRequest/) does for a window; without it they are left out and counted (`Elided`).
Upstream's `StatusItemsOptions`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Pid` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |
| `MaxDepth` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |
| `Interactive` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) |  |
| `OffscreenItems` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) |  |
| `TimeoutMs` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |

## Properties

<a id="E2E_Desktop_StatusItemsRequest_Interactive_"></a>
<a id="E2E_Desktop_StatusItemsRequest_Interactive"></a>

### Interactive


```csharp
public bool Interactive { get; init; }
```


**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Desktop_StatusItemsRequest_MaxDepth_"></a>
<a id="E2E_Desktop_StatusItemsRequest_MaxDepth"></a>

### MaxDepth


```csharp
public int MaxDepth { get; init; }
```


**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Desktop_StatusItemsRequest_OffscreenItems_"></a>
<a id="E2E_Desktop_StatusItemsRequest_OffscreenItems"></a>

### OffscreenItems


```csharp
public bool OffscreenItems { get; init; }
```


**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Desktop_StatusItemsRequest_Pid_"></a>
<a id="E2E_Desktop_StatusItemsRequest_Pid"></a>

### Pid


```csharp
public int Pid { get; init; }
```


**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Desktop_StatusItemsRequest_TimeoutMs_"></a>
<a id="E2E_Desktop_StatusItemsRequest_TimeoutMs"></a>

### TimeoutMs


```csharp
public int TimeoutMs { get; init; }
```


**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)
