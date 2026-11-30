---
title: "ActRequest"
description: "The options of ActAsync(ActRequest)."
editUrl: false
prev: false
next: false
sidebar:
  label: "ActRequest"
  hidden: true
---

<a id="E2E_Desktop_ActRequest"></a>

Namespace: [E2E.Desktop](/api/E2E.Desktop/)


```csharp
public sealed record ActRequest : IEquatable<ActRequest>
```


The options of [ActAsync(ActRequest)](/api/E2E.Desktop/IDesktopDriver/#E2E_Desktop_IDesktopDriver_ActAsync_E2E_Desktop_ActRequest_).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;ActRequest&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/DesktopDriver.cs)

## Properties

<a id="E2E_Desktop_ActRequest_Action_"></a>
<a id="E2E_Desktop_ActRequest_Action"></a>

### Action


```csharp
public required string Action { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Desktop_ActRequest_Direction_"></a>
<a id="E2E_Desktop_ActRequest_Direction"></a>

### Direction


```csharp
public string? Direction { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Desktop_ActRequest_InputId_"></a>
<a id="E2E_Desktop_ActRequest_InputId"></a>

### InputId


```csharp
public uint? InputId { get; init; }
```


Names the action, so [CancelInput(uint)](/api/E2E.Desktop/IDesktopDriver/#E2E_Desktop_IDesktopDriver_CancelInput_System_UInt32_) can stop it before it sends input.

**Value:** [uint?](https://learn.microsoft.com/dotnet/api/system.uint32)

<a id="E2E_Desktop_ActRequest_Pages_"></a>
<a id="E2E_Desktop_ActRequest_Pages"></a>

### Pages


```csharp
public double? Pages { get; init; }
```


**Value:** [double?](https://learn.microsoft.com/dotnet/api/system.double)

<a id="E2E_Desktop_ActRequest_Physical_"></a>
<a id="E2E_Desktop_ActRequest_Physical"></a>

### Physical


```csharp
public bool? Physical { get; init; }
```


**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Desktop_ActRequest_Ref_"></a>
<a id="E2E_Desktop_ActRequest_Ref"></a>

### Ref


```csharp
public required string Ref { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Desktop_ActRequest_TimeoutMs_"></a>
<a id="E2E_Desktop_ActRequest_TimeoutMs"></a>

### TimeoutMs


```csharp
public int TimeoutMs { get; init; }
```


**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Desktop_ActRequest_Value_"></a>
<a id="E2E_Desktop_ActRequest_Value"></a>

### Value


```csharp
public string? Value { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
