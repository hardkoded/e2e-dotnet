---
title: "SnapshotWindow"
description: "The window a snapshot read, upstream's RawSnapshot.window."
editUrl: false
prev: false
next: false
sidebar:
  label: "SnapshotWindow"
  hidden: true
---

<a id="E2E_Desktop_SnapshotWindow"></a>

Namespace: [E2E.Desktop](/api/E2E.Desktop/)


```csharp
public sealed record SnapshotWindow : IEquatable<SnapshotWindow>
```


The window a snapshot read, upstream's `RawSnapshot.window`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;SnapshotWindow&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/DesktopDriver.cs)

## Constructors

<a id="E2E_Desktop_SnapshotWindow__ctor_"></a>
<a id="E2E_Desktop_SnapshotWindow__ctor_System_String_System_String_"></a>

### SnapshotWindow(string, string?)


```csharp
public SnapshotWindow(string Id, string? Title)
```


The window a snapshot read, upstream's `RawSnapshot.window`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Id` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `Title` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

## Properties

<a id="E2E_Desktop_SnapshotWindow_Id_"></a>
<a id="E2E_Desktop_SnapshotWindow_Id"></a>

### Id


```csharp
public string Id { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Desktop_SnapshotWindow_Title_"></a>
<a id="E2E_Desktop_SnapshotWindow_Title"></a>

### Title


```csharp
public string? Title { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
