---
title: "RawSnapshot"
description: "The data of a driver snapshot. Port of upstream's RawSnapshot."
editUrl: false
prev: false
next: false
sidebar:
  label: "RawSnapshot"
  hidden: true
---

<a id="E2E_Desktop_RawSnapshot"></a>

Namespace: [E2E.Desktop](/api/E2E.Desktop/)


```csharp
public sealed record RawSnapshot : IEquatable<RawSnapshot>
```


The `data` of a driver `snapshot`. Port of upstream's `RawSnapshot`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;RawSnapshot&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/DesktopDriver.cs)

## Properties

<a id="E2E_Desktop_RawSnapshot_App_"></a>
<a id="E2E_Desktop_RawSnapshot_App"></a>

### App


```csharp
public string? App { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Desktop_RawSnapshot_Complete_"></a>
<a id="E2E_Desktop_RawSnapshot_Complete"></a>

### Complete


```csharp
public bool? Complete { get; init; }
```


**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Desktop_RawSnapshot_RootUnread_"></a>
<a id="E2E_Desktop_RawSnapshot_RootUnread"></a>

### RootUnread


```csharp
public bool? RootUnread { get; init; }
```


The app did not answer for the window itself: the tree is a bare window, no window read yet.

**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Desktop_RawSnapshot_SnapshotId_"></a>
<a id="E2E_Desktop_RawSnapshot_SnapshotId"></a>

### SnapshotId


```csharp
public required string SnapshotId { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Desktop_RawSnapshot_TimedOut_"></a>
<a id="E2E_Desktop_RawSnapshot_TimedOut"></a>

### TimedOut


```csharp
public bool? TimedOut { get; init; }
```


The deadline stopped the read, as opposed to a stall or a limit.

**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Desktop_RawSnapshot_Tree_"></a>
<a id="E2E_Desktop_RawSnapshot_Tree"></a>

### Tree


```csharp
public required RawNode Tree { get; init; }
```


**Value:** [RawNode](/api/E2E.Desktop/RawNode/)

<a id="E2E_Desktop_RawSnapshot_Truncated_"></a>
<a id="E2E_Desktop_RawSnapshot_Truncated"></a>

### Truncated


```csharp
public bool? Truncated { get; init; }
```


**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Desktop_RawSnapshot_Window_"></a>
<a id="E2E_Desktop_RawSnapshot_Window"></a>

### Window


```csharp
public SnapshotWindow? Window { get; init; }
```


**Value:** [SnapshotWindow](/api/E2E.Desktop/SnapshotWindow/)
