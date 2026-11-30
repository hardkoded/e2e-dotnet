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
<a id="E2E_Desktop_Launched__ctor_System_Int32_System_String_System_String_System_Nullable_System_Int64__"></a>

### Launched(int, string, string?, long?)


```csharp
public Launched(int Pid, string App, string? BundleId = null, long? Started = null)
```


The process a launch started. Port of upstream's `Launched`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Pid` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |
| `App` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `BundleId` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `Started` | [long?](https://learn.microsoft.com/dotnet/api/system.int64) |  |

## Properties

<a id="E2E_Desktop_Launched_App_"></a>
<a id="E2E_Desktop_Launched_App"></a>

### App


```csharp
public string App { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Desktop_Launched_BundleId_"></a>
<a id="E2E_Desktop_Launched_BundleId"></a>

### BundleId


```csharp
public string? BundleId { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Desktop_Launched_Pid_"></a>
<a id="E2E_Desktop_Launched_Pid"></a>

### Pid


```csharp
public int Pid { get; init; }
```


**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Desktop_Launched_Started_"></a>
<a id="E2E_Desktop_Launched_Started"></a>

### Started


```csharp
public long? Started { get; init; }
```


**Value:** [long?](https://learn.microsoft.com/dotnet/api/system.int64)
