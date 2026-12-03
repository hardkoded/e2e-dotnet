---
title: "Launched"
description: "The process a launch started. Port of upstream's Launched."
editUrl: false
prev: false
next: false
sidebar:
  label: "Launched"
  hidden: true
---

<a id="E2E_Desktop_Launched"></a>

Namespace: [E2E.Desktop](/api/E2E.Desktop/)


```csharp
public sealed record Launched : IEquatable<Launched>
```


The process a launch started. Port of upstream's `Launched`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;Launched&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/DesktopDriver.cs)

## Constructors

<a id="E2E_Desktop_Launched__ctor_"></a>
<a id="E2E_Desktop_Launched__ctor_System_Int32_System_String_System_String_System_Nullable_System_Int64__System_Collections_Generic_IReadOnlyList_System_Int32__"></a>

### `Launched(int, string, string?, long?, IReadOnlyList<int>?)`


```csharp
public Launched(int Pid, string App, string? BundleId = null, long? Started = null, IReadOnlyList<int>? RunningBefore = null)
```


The process a launch started. Port of upstream's `Launched`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Pid` | [int](https://learn.microsoft.com/dotnet/api/system.int32) | The process the launch started. |
| `App` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The app's name. |
| `BundleId` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The app's bundle id. |
| `Started` | [long?](https://learn.microsoft.com/dotnet/api/system.int64) | When the process started, as the driver claimed it. |
| `RunningBefore` | [IReadOnlyList&lt;int&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1) | The copies of the app that ran before the launch, which the launch never claims; null from a driver that does not report them. |

## Properties

<a id="E2E_Desktop_Launched_App_"></a>
<a id="E2E_Desktop_Launched_App"></a>

### App


```csharp
public string App { get; init; }
```


The app's name.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Desktop_Launched_BundleId_"></a>
<a id="E2E_Desktop_Launched_BundleId"></a>

### BundleId


```csharp
public string? BundleId { get; init; }
```


The app's bundle id.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Desktop_Launched_Pid_"></a>
<a id="E2E_Desktop_Launched_Pid"></a>

### Pid


```csharp
public int Pid { get; init; }
```


The process the launch started.

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Desktop_Launched_RunningBefore_"></a>
<a id="E2E_Desktop_Launched_RunningBefore"></a>

### RunningBefore


```csharp
public IReadOnlyList<int>? RunningBefore { get; init; }
```


The copies of the app that ran before the launch, which the launch never claims; null from a driver that does not report them.

**Value:** [IReadOnlyList&lt;int&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Desktop_Launched_Started_"></a>
<a id="E2E_Desktop_Launched_Started"></a>

### Started


```csharp
public long? Started { get; init; }
```


When the process started, as the driver claimed it.

**Value:** [long?](https://learn.microsoft.com/dotnet/api/system.int64)
