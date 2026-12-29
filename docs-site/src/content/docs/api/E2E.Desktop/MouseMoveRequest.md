---
title: "MouseMoveRequest"
description: "The options of MouseMoveAsync(MouseMoveRequest). Upstream's MouseMoveOptions."
editUrl: false
prev: false
next: false
sidebar:
  label: "MouseMoveRequest"
  hidden: true
---

<a id="E2E_Desktop_MouseMoveRequest"></a>

Namespace: [E2E.Desktop](/api/E2E.Desktop/)


```csharp
public sealed record MouseMoveRequest : IEquatable<MouseMoveRequest>
```


The options of [MouseMoveAsync(MouseMoveRequest)](/api/E2E.Desktop/IDesktopDriver/#E2E_Desktop_IDesktopDriver_MouseMoveAsync_E2E_Desktop_MouseMoveRequest_). Upstream's `MouseMoveOptions`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;MouseMoveRequest&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/DesktopDriver.cs)

## Properties

<a id="E2E_Desktop_MouseMoveRequest_InputId_"></a>
<a id="E2E_Desktop_MouseMoveRequest_InputId"></a>

### InputId


```csharp
public uint? InputId { get; init; }
```


Names the move, so [CancelInput(uint)](/api/E2E.Desktop/IDesktopDriver/#E2E_Desktop_IDesktopDriver_CancelInput_System_UInt32_) can stop it before it sends input.

**Value:** [uint?](https://learn.microsoft.com/dotnet/api/system.uint32)

<a id="E2E_Desktop_MouseMoveRequest_PointerHolder_"></a>
<a id="E2E_Desktop_MouseMoveRequest_PointerHolder"></a>

### PointerHolder


```csharp
public uint PointerHolder { get; init; }
```


Names the session holding the pointer (an id from [InputId()](/api/E2E.Desktop/IDesktopDriver/#E2E_Desktop_IDesktopDriver_InputId)), so held buttons send drag events and [ReleasePointerAsync(uint)](/api/E2E.Desktop/IDesktopDriver/#E2E_Desktop_IDesktopDriver_ReleasePointerAsync_System_UInt32_) releases them.

**Value:** [uint](https://learn.microsoft.com/dotnet/api/system.uint32)

<a id="E2E_Desktop_MouseMoveRequest_Steps_"></a>
<a id="E2E_Desktop_MouseMoveRequest_Steps"></a>

### Steps


```csharp
public int? Steps { get; init; }
```


Pointer events along the path from the last point to the destination; null is one, or interpolated steps while a button is held.

**Value:** [int?](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Desktop_MouseMoveRequest_Target_"></a>
<a id="E2E_Desktop_MouseMoveRequest_Target"></a>

### Target


```csharp
public PointerTarget? Target { get; init; }
```


**Value:** [PointerTarget](/api/E2E.Desktop/PointerTarget/)

<a id="E2E_Desktop_MouseMoveRequest_TimeoutMs_"></a>
<a id="E2E_Desktop_MouseMoveRequest_TimeoutMs"></a>

### TimeoutMs


```csharp
public int TimeoutMs { get; init; }
```


**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Desktop_MouseMoveRequest_X_"></a>
<a id="E2E_Desktop_MouseMoveRequest_X"></a>

### X


```csharp
public double X { get; init; }
```


**Value:** [double](https://learn.microsoft.com/dotnet/api/system.double)

<a id="E2E_Desktop_MouseMoveRequest_Y_"></a>
<a id="E2E_Desktop_MouseMoveRequest_Y"></a>

### Y


```csharp
public double Y { get; init; }
```


**Value:** [double](https://learn.microsoft.com/dotnet/api/system.double)
