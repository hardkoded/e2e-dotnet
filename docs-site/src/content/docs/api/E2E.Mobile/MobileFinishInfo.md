---
title: "MobileFinishInfo"
description: "What the engine's prepare Dispose hands its devices, once per run and target, after the last worker ended."
editUrl: false
prev: false
next: false
sidebar:
  label: "MobileFinishInfo"
  hidden: true
---

<a id="E2E_Mobile_MobileFinishInfo"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public sealed record MobileFinishInfo : IEquatable<MobileFinishInfo>
```


What the engine's prepare `Dispose` hands its devices, once per run and target, after the last worker ended.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;MobileFinishInfo&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/DevicePool.cs)

## Properties

<a id="E2E_Mobile_MobileFinishInfo_CleanupTimeout_"></a>
<a id="E2E_Mobile_MobileFinishInfo_CleanupTimeout"></a>

### CleanupTimeout


```csharp
public TimeSpan CleanupTimeout { get; init; }
```


How long finish may take before it gives up on a close, which it does without failing.

**Value:** [TimeSpan](https://learn.microsoft.com/dotnet/api/system.timespan)

<a id="E2E_Mobile_MobileFinishInfo_Env_"></a>
<a id="E2E_Mobile_MobileFinishInfo_Env"></a>

### Env


```csharp
public required IReadOnlyDictionary<string, string?> Env { get; init; }
```


**Value:** [IReadOnlyDictionary&lt;string, string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

<a id="E2E_Mobile_MobileFinishInfo_HostId_"></a>
<a id="E2E_Mobile_MobileFinishInfo_HostId"></a>

### HostId


```csharp
public string? HostId { get; init; }
```


The `launch()` host finishing the target; the target is held by one host.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_MobileFinishInfo_Log_"></a>
<a id="E2E_Mobile_MobileFinishInfo_Log"></a>

### Log


```csharp
public required Action<string> Log { get; init; }
```


**Value:** [Action&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.action-1)

<a id="E2E_Mobile_MobileFinishInfo_RunId_"></a>
<a id="E2E_Mobile_MobileFinishInfo_RunId"></a>

### RunId


```csharp
public required string RunId { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_MobileFinishInfo_TargetName_"></a>
<a id="E2E_Mobile_MobileFinishInfo_TargetName"></a>

### TargetName


```csharp
public required string TargetName { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
