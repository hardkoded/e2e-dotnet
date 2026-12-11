---
title: "SnapshotRequest"
description: "The options of SnapshotAsync(SnapshotRequest). OffscreenItems reads the items of a long list that are out of view too, after the rest of the window, as far a..."
editUrl: false
prev: false
next: false
sidebar:
  label: "SnapshotRequest"
  hidden: true
---

<a id="E2E_Desktop_SnapshotRequest"></a>

Namespace: [E2E.Desktop](/api/E2E.Desktop/)


```csharp
public sealed record SnapshotRequest : IEquatable<SnapshotRequest>
```


The options of [SnapshotAsync(SnapshotRequest)](/api/E2E.Desktop/IDesktopDriver/#E2E_Desktop_IDesktopDriver_SnapshotAsync_E2E_Desktop_SnapshotRequest_). `OffscreenItems` reads the items of a long list that are out of view too, after the
rest of the window, as far as the node budget and the deadline go; without it they are left out and counted (`Elided`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;SnapshotRequest&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/DesktopDriver.cs)

## Constructors

<a id="E2E_Desktop_SnapshotRequest__ctor_"></a>
<a id="E2E_Desktop_SnapshotRequest__ctor_System_Int32_System_String_System_Int32_System_Boolean_System_Boolean_System_Int32_"></a>

### SnapshotRequest(int, string, int, bool, bool, int)


```csharp
public SnapshotRequest(int Pid, string WindowId, int MaxDepth, bool Interactive, bool OffscreenItems, int TimeoutMs)
```


The options of [SnapshotAsync(SnapshotRequest)](/api/E2E.Desktop/IDesktopDriver/#E2E_Desktop_IDesktopDriver_SnapshotAsync_E2E_Desktop_SnapshotRequest_). `OffscreenItems` reads the items of a long list that are out of view too, after the
rest of the window, as far as the node budget and the deadline go; without it they are left out and counted (`Elided`).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Pid` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |
| `WindowId` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `MaxDepth` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |
| `Interactive` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) |  |
| `OffscreenItems` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) |  |
| `TimeoutMs` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |

## Properties

<a id="E2E_Desktop_SnapshotRequest_Interactive_"></a>
<a id="E2E_Desktop_SnapshotRequest_Interactive"></a>

### Interactive


```csharp
public bool Interactive { get; init; }
```


**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Desktop_SnapshotRequest_MaxDepth_"></a>
<a id="E2E_Desktop_SnapshotRequest_MaxDepth"></a>

### MaxDepth


```csharp
public int MaxDepth { get; init; }
```


**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Desktop_SnapshotRequest_OffscreenItems_"></a>
<a id="E2E_Desktop_SnapshotRequest_OffscreenItems"></a>

### OffscreenItems


```csharp
public bool OffscreenItems { get; init; }
```


**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Desktop_SnapshotRequest_Pid_"></a>
<a id="E2E_Desktop_SnapshotRequest_Pid"></a>

### Pid


```csharp
public int Pid { get; init; }
```


**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Desktop_SnapshotRequest_TimeoutMs_"></a>
<a id="E2E_Desktop_SnapshotRequest_TimeoutMs"></a>

### TimeoutMs


```csharp
public int TimeoutMs { get; init; }
```


**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Desktop_SnapshotRequest_WindowId_"></a>
<a id="E2E_Desktop_SnapshotRequest_WindowId"></a>

### WindowId


```csharp
public string WindowId { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
