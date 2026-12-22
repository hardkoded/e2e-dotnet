---
title: "DeviceReleaseContext"
description: "Handed to release, once per lease at the end of the run."
editUrl: false
prev: false
next: false
sidebar:
  label: "DeviceReleaseContext"
  hidden: true
---

<a id="E2E_Mobile_DeviceReleaseContext"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public sealed record DeviceReleaseContext : IEquatable<DeviceReleaseContext>
```


Handed to release, once per lease at the end of the run.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;DeviceReleaseContext&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/DeviceProvider.cs)

## Properties

<a id="E2E_Mobile_DeviceReleaseContext_Env_"></a>
<a id="E2E_Mobile_DeviceReleaseContext_Env"></a>

### Env


```csharp
public required IReadOnlyDictionary<string, string?> Env { get; init; }
```


The run's environment, the same acquire saw.

**Value:** [IReadOnlyDictionary&lt;string, string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

<a id="E2E_Mobile_DeviceReleaseContext_Log_"></a>
<a id="E2E_Mobile_DeviceReleaseContext_Log"></a>

### Log


```csharp
public required Action<string> Log { get; init; }
```


**Value:** [Action&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.action-1)

<a id="E2E_Mobile_DeviceReleaseContext_RunId_"></a>
<a id="E2E_Mobile_DeviceReleaseContext_RunId"></a>

### RunId


```csharp
public required string RunId { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_DeviceReleaseContext_TargetName_"></a>
<a id="E2E_Mobile_DeviceReleaseContext_TargetName"></a>

### TargetName


```csharp
public required string TargetName { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_DeviceReleaseContext_Timeout_"></a>
<a id="E2E_Mobile_DeviceReleaseContext_Timeout"></a>

### Timeout


```csharp
public TimeSpan? Timeout { get; init; }
```


Remaining cleanup budget when `ReleaseAsync` starts (upstream's `timeoutMs`).

**Value:** [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan)
