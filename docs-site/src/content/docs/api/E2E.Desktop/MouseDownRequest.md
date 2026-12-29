---
title: "MouseDownRequest"
description: "The options of MouseDownAsync(MouseDownRequest). Upstream's MouseDownOptions."
editUrl: false
prev: false
next: false
sidebar:
  label: "MouseDownRequest"
  hidden: true
---

<a id="E2E_Desktop_MouseDownRequest"></a>

Namespace: [E2E.Desktop](/api/E2E.Desktop/)


```csharp
public sealed record MouseDownRequest : IEquatable<MouseDownRequest>
```


The options of [MouseDownAsync(MouseDownRequest)](/api/E2E.Desktop/IDesktopDriver/#E2E_Desktop_IDesktopDriver_MouseDownAsync_E2E_Desktop_MouseDownRequest_). Upstream's `MouseDownOptions`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;MouseDownRequest&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/DesktopDriver.cs)

## Properties

<a id="E2E_Desktop_MouseDownRequest_Button_"></a>
<a id="E2E_Desktop_MouseDownRequest_Button"></a>

### Button


```csharp
public required string Button { get; init; }
```


`left`, `right`, or `middle`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Desktop_MouseDownRequest_InputId_"></a>
<a id="E2E_Desktop_MouseDownRequest_InputId"></a>

### InputId


```csharp
public uint? InputId { get; init; }
```


**Value:** [uint?](https://learn.microsoft.com/dotnet/api/system.uint32)

<a id="E2E_Desktop_MouseDownRequest_PointerHolder_"></a>
<a id="E2E_Desktop_MouseDownRequest_PointerHolder"></a>

### PointerHolder


```csharp
public uint PointerHolder { get; init; }
```


**Value:** [uint](https://learn.microsoft.com/dotnet/api/system.uint32)

<a id="E2E_Desktop_MouseDownRequest_Target_"></a>
<a id="E2E_Desktop_MouseDownRequest_Target"></a>

### Target


```csharp
public PointerTarget? Target { get; init; }
```


**Value:** [PointerTarget](/api/E2E.Desktop/PointerTarget/)

<a id="E2E_Desktop_MouseDownRequest_TimeoutMs_"></a>
<a id="E2E_Desktop_MouseDownRequest_TimeoutMs"></a>

### TimeoutMs


```csharp
public int TimeoutMs { get; init; }
```


**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Desktop_MouseDownRequest_X_"></a>
<a id="E2E_Desktop_MouseDownRequest_X"></a>

### X


```csharp
public double X { get; init; }
```


**Value:** [double](https://learn.microsoft.com/dotnet/api/system.double)

<a id="E2E_Desktop_MouseDownRequest_Y_"></a>
<a id="E2E_Desktop_MouseDownRequest_Y"></a>

### Y


```csharp
public double Y { get; init; }
```


**Value:** [double](https://learn.microsoft.com/dotnet/api/system.double)
