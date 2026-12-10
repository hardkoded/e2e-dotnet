---
title: "RunningCopy"
description: "A copy of an app that runs now, as RunningCopiesAsync answers: one a session may attach to. Upstream's RunningCopy."
editUrl: false
prev: false
next: false
sidebar:
  label: "RunningCopy"
  hidden: true
---

<a id="E2E_Desktop_RunningCopy"></a>

Namespace: [E2E.Desktop](/api/E2E.Desktop/)


```csharp
public sealed record RunningCopy : IEquatable<RunningCopy>
```


A copy of an app that runs now, as `RunningCopiesAsync` answers: one a session may attach to. Upstream's `RunningCopy`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;RunningCopy&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/DesktopDriver.cs)

## Constructors

<a id="E2E_Desktop_RunningCopy__ctor_"></a>
<a id="E2E_Desktop_RunningCopy__ctor_System_Int32_System_String_System_String_System_Nullable_System_Int64__System_Boolean_"></a>

### RunningCopy(int, string, string, long?, bool)


```csharp
public RunningCopy(int Pid, string App, string BundleId, long? Started, bool Active)
```


A copy of an app that runs now, as `RunningCopiesAsync` answers: one a session may attach to. Upstream's `RunningCopy`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Pid` | [int](https://learn.microsoft.com/dotnet/api/system.int32) | The process. |
| `App` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The app's name. |
| `BundleId` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The app's bundle id. |
| `Started` | [long?](https://learn.microsoft.com/dotnet/api/system.int64) | When the process started, in microseconds since the epoch. |
| `Active` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) | The app is the active one, in front of every other. |

## Properties

<a id="E2E_Desktop_RunningCopy_Active_"></a>
<a id="E2E_Desktop_RunningCopy_Active"></a>

### Active


```csharp
public bool Active { get; init; }
```


The app is the active one, in front of every other.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Desktop_RunningCopy_App_"></a>
<a id="E2E_Desktop_RunningCopy_App"></a>

### App


```csharp
public string App { get; init; }
```


The app's name.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Desktop_RunningCopy_BundleId_"></a>
<a id="E2E_Desktop_RunningCopy_BundleId"></a>

### BundleId


```csharp
public string BundleId { get; init; }
```


The app's bundle id.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Desktop_RunningCopy_Pid_"></a>
<a id="E2E_Desktop_RunningCopy_Pid"></a>

### Pid


```csharp
public int Pid { get; init; }
```


The process.

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Desktop_RunningCopy_Started_"></a>
<a id="E2E_Desktop_RunningCopy_Started"></a>

### Started


```csharp
public long? Started { get; init; }
```


When the process started, in microseconds since the epoch.

**Value:** [long?](https://learn.microsoft.com/dotnet/api/system.int64)
