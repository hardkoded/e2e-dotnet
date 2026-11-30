---
title: "LaunchRequest"
description: "The options of LaunchAsync(LaunchRequest)."
editUrl: false
prev: false
next: false
sidebar:
  label: "LaunchRequest"
  hidden: true
---

<a id="E2E_Desktop_LaunchRequest"></a>

Namespace: [E2E.Desktop](/api/E2E.Desktop/)


```csharp
public sealed record LaunchRequest : IEquatable<LaunchRequest>
```


The options of [LaunchAsync(LaunchRequest)](/api/E2E.Desktop/IDesktopDriver/#E2E_Desktop_IDesktopDriver_LaunchAsync_E2E_Desktop_LaunchRequest_).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;LaunchRequest&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/DesktopDriver.cs)

## Properties

<a id="E2E_Desktop_LaunchRequest_Activate_"></a>
<a id="E2E_Desktop_LaunchRequest_Activate"></a>

### Activate


```csharp
public bool Activate { get; init; }
```


**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Desktop_LaunchRequest_Arguments_"></a>
<a id="E2E_Desktop_LaunchRequest_Arguments"></a>

### Arguments


```csharp
public IReadOnlyList<string> Arguments { get; init; }
```


**Value:** [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Desktop_LaunchRequest_BundleId_"></a>
<a id="E2E_Desktop_LaunchRequest_BundleId"></a>

### BundleId


```csharp
public string? BundleId { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Desktop_LaunchRequest_ClaimMs_"></a>
<a id="E2E_Desktop_LaunchRequest_ClaimMs"></a>

### ClaimMs


```csharp
public int ClaimMs { get; init; }
```


How long that search may take once `open` has exited.

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Desktop_LaunchRequest_Environment_"></a>
<a id="E2E_Desktop_LaunchRequest_Environment"></a>

### Environment


```csharp
public IReadOnlyDictionary<string, string> Environment { get; init; }
```


**Value:** [IReadOnlyDictionary&lt;string, string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

<a id="E2E_Desktop_LaunchRequest_InputId_"></a>
<a id="E2E_Desktop_LaunchRequest_InputId"></a>

### InputId


```csharp
public uint? InputId { get; init; }
```


Names the launch, so [CancelInput(uint)](/api/E2E.Desktop/IDesktopDriver/#E2E_Desktop_IDesktopDriver_CancelInput_System_UInt32_) can stop it before it starts the app.

**Value:** [uint?](https://learn.microsoft.com/dotnet/api/system.uint32)

<a id="E2E_Desktop_LaunchRequest_Path_"></a>
<a id="E2E_Desktop_LaunchRequest_Path"></a>

### Path


```csharp
public string? Path { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Desktop_LaunchRequest_TimeoutMs_"></a>
<a id="E2E_Desktop_LaunchRequest_TimeoutMs"></a>

### TimeoutMs


```csharp
public int TimeoutMs { get; init; }
```


The whole launch's budget: `open`, then the search for the process it started.

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Desktop_LaunchRequest_Token_"></a>
<a id="E2E_Desktop_LaunchRequest_Token"></a>

### Token


```csharp
public required string Token { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
