---
title: "PressRequest"
description: "The options of PressAsync(PressRequest)."
editUrl: false
prev: false
next: false
sidebar:
  label: "PressRequest"
  hidden: true
---

<a id="E2E_Desktop_PressRequest"></a>

Namespace: [E2E.Desktop](/api/E2E.Desktop/)


```csharp
public sealed record PressRequest : IEquatable<PressRequest>
```


The options of [PressAsync(PressRequest)](/api/E2E.Desktop/IDesktopDriver/#E2E_Desktop_IDesktopDriver_PressAsync_E2E_Desktop_PressRequest_).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;PressRequest&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/DesktopDriver.cs)

## Properties

<a id="E2E_Desktop_PressRequest_Combo_"></a>
<a id="E2E_Desktop_PressRequest_Combo"></a>

### Combo


```csharp
public required string Combo { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Desktop_PressRequest_FocusedRef_"></a>
<a id="E2E_Desktop_PressRequest_FocusedRef"></a>

### FocusedRef


```csharp
public string? FocusedRef { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Desktop_PressRequest_InputId_"></a>
<a id="E2E_Desktop_PressRequest_InputId"></a>

### InputId


```csharp
public uint? InputId { get; init; }
```


**Value:** [uint?](https://learn.microsoft.com/dotnet/api/system.uint32)

<a id="E2E_Desktop_PressRequest_Physical_"></a>
<a id="E2E_Desktop_PressRequest_Physical"></a>

### Physical


```csharp
public bool Physical { get; init; }
```


**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Desktop_PressRequest_Pid_"></a>
<a id="E2E_Desktop_PressRequest_Pid"></a>

### Pid


```csharp
public int Pid { get; init; }
```


**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Desktop_PressRequest_TimeoutMs_"></a>
<a id="E2E_Desktop_PressRequest_TimeoutMs"></a>

### TimeoutMs


```csharp
public int TimeoutMs { get; init; }
```


**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Desktop_PressRequest_WindowId_"></a>
<a id="E2E_Desktop_PressRequest_WindowId"></a>

### WindowId


```csharp
public required string WindowId { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
