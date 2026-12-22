---
title: "SessionOwner"
description: "What names a slot's session: the target, and the launch() host holding it, if one does. Upstream's SessionOwner (pool.ts)."
editUrl: false
prev: false
next: false
sidebar:
  label: "SessionOwner"
  hidden: true
---

<a id="E2E_Mobile_SessionOwner"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public readonly record struct SessionOwner : IEquatable<SessionOwner>
```


What names a slot's session: the target, and the `launch()` host holding it, if one does. Upstream's `SessionOwner` (`pool.ts`).

**Implements:** [IEquatable&lt;SessionOwner&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/DevicePool.cs)

## Constructors

<a id="E2E_Mobile_SessionOwner__ctor_"></a>
<a id="E2E_Mobile_SessionOwner__ctor_System_String_System_String_System_String_"></a>

### SessionOwner(string, string?, string?)


```csharp
public SessionOwner(string TargetName, string? HostId = null, string? RunId = null)
```


What names a slot's session: the target, and the `launch()` host holding it, if one does. Upstream's `SessionOwner` (`pool.ts`).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `TargetName` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `HostId` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `RunId` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

## Properties

<a id="E2E_Mobile_SessionOwner_HostId_"></a>
<a id="E2E_Mobile_SessionOwner_HostId"></a>

### HostId


```csharp
public string? HostId { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_SessionOwner_RunId_"></a>
<a id="E2E_Mobile_SessionOwner_RunId"></a>

### RunId


```csharp
public string? RunId { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_SessionOwner_TargetName_"></a>
<a id="E2E_Mobile_SessionOwner_TargetName"></a>

### TargetName


```csharp
public string TargetName { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
