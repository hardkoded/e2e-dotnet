---
title: "DriverStatus"
description: "What Status() answers."
editUrl: false
prev: false
next: false
sidebar:
  label: "DriverStatus"
  hidden: true
---

<a id="E2E_Desktop_DriverStatus"></a>

Namespace: [E2E.Desktop](/api/E2E.Desktop/)


```csharp
public sealed record DriverStatus : IEquatable<DriverStatus>
```


What [Status()](/api/E2E.Desktop/IDesktopDriver/#E2E_Desktop_IDesktopDriver_Status) answers.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;DriverStatus&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/DesktopDriver.cs)

## Constructors

<a id="E2E_Desktop_DriverStatus__ctor_"></a>
<a id="E2E_Desktop_DriverStatus__ctor_System_Boolean_System_Boolean_"></a>

### DriverStatus(bool, bool)


```csharp
public DriverStatus(bool Accessibility, bool ScreenRecording)
```


What [Status()](/api/E2E.Desktop/IDesktopDriver/#E2E_Desktop_IDesktopDriver_Status) answers.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Accessibility` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) |  |
| `ScreenRecording` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) |  |

## Properties

<a id="E2E_Desktop_DriverStatus_Accessibility_"></a>
<a id="E2E_Desktop_DriverStatus_Accessibility"></a>

### Accessibility


```csharp
public bool Accessibility { get; init; }
```


**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Desktop_DriverStatus_ScreenRecording_"></a>
<a id="E2E_Desktop_DriverStatus_ScreenRecording"></a>

### ScreenRecording


```csharp
public bool ScreenRecording { get; init; }
```


**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)
