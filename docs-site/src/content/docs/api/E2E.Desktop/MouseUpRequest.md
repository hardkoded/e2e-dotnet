---
title: "MouseUpRequest"
description: "The options of MouseUpAsync(MouseUpRequest). Upstream's MouseUpOptions."
editUrl: false
prev: false
next: false
sidebar:
  label: "MouseUpRequest"
  hidden: true
---

<a id="E2E_Desktop_MouseUpRequest"></a>

Namespace: [E2E.Desktop](/api/E2E.Desktop/)


```csharp
public sealed record MouseUpRequest : IEquatable<MouseUpRequest>
```


The options of [MouseUpAsync(MouseUpRequest)](/api/E2E.Desktop/IDesktopDriver/#E2E_Desktop_IDesktopDriver_MouseUpAsync_E2E_Desktop_MouseUpRequest_). Upstream's `MouseUpOptions`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;MouseUpRequest&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/DesktopDriver.cs)

## Properties

<a id="E2E_Desktop_MouseUpRequest_Button_"></a>
<a id="E2E_Desktop_MouseUpRequest_Button"></a>

### Button


```csharp
public required string Button { get; init; }
```


`left`, `right`, or `middle`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Desktop_MouseUpRequest_InputId_"></a>
<a id="E2E_Desktop_MouseUpRequest_InputId"></a>

### InputId


```csharp
public uint? InputId { get; init; }
```


**Value:** [uint?](https://learn.microsoft.com/dotnet/api/system.uint32)

<a id="E2E_Desktop_MouseUpRequest_PointerHolder_"></a>
<a id="E2E_Desktop_MouseUpRequest_PointerHolder"></a>

### PointerHolder


```csharp
public uint PointerHolder { get; init; }
```


**Value:** [uint](https://learn.microsoft.com/dotnet/api/system.uint32)

<a id="E2E_Desktop_MouseUpRequest_TimeoutMs_"></a>
<a id="E2E_Desktop_MouseUpRequest_TimeoutMs"></a>

### TimeoutMs


```csharp
public int TimeoutMs { get; init; }
```


**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)
