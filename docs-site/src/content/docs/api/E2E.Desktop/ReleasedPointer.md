---
title: "ReleasedPointer"
description: "What ReleasePointerAsync(uint) answers: how many buttons were released."
editUrl: false
prev: false
next: false
sidebar:
  label: "ReleasedPointer"
  hidden: true
---

<a id="E2E_Desktop_ReleasedPointer"></a>

Namespace: [E2E.Desktop](/api/E2E.Desktop/)


```csharp
public sealed record ReleasedPointer : IEquatable<ReleasedPointer>
```


What [ReleasePointerAsync(uint)](/api/E2E.Desktop/IDesktopDriver/#E2E_Desktop_IDesktopDriver_ReleasePointerAsync_System_UInt32_) answers: how many buttons were released.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;ReleasedPointer&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/DesktopDriver.cs)

## Constructors

<a id="E2E_Desktop_ReleasedPointer__ctor_"></a>
<a id="E2E_Desktop_ReleasedPointer__ctor_System_Int32_"></a>

### ReleasedPointer(int)


```csharp
public ReleasedPointer(int Released)
```


What [ReleasePointerAsync(uint)](/api/E2E.Desktop/IDesktopDriver/#E2E_Desktop_IDesktopDriver_ReleasePointerAsync_System_UInt32_) answers: how many buttons were released.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Released` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |

## Properties

<a id="E2E_Desktop_ReleasedPointer_Released_"></a>
<a id="E2E_Desktop_ReleasedPointer_Released"></a>

### Released


```csharp
public int Released { get; init; }
```


**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)
