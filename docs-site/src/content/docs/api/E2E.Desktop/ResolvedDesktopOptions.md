---
title: "ResolvedDesktopOptions"
description: "The options with defaults applied, checked once at config load. Port of upstream's ResolvedDesktopOptions."
editUrl: false
prev: false
next: false
sidebar:
  label: "ResolvedDesktopOptions"
  hidden: true
---

<a id="E2E_Desktop_ResolvedDesktopOptions"></a>

Namespace: [E2E.Desktop](/api/E2E.Desktop/)


```csharp
public sealed record ResolvedDesktopOptions : IEquatable<ResolvedDesktopOptions>
```


The options with defaults applied, checked once at config load. Port of upstream's `ResolvedDesktopOptions`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;ResolvedDesktopOptions&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/DesktopOptions.cs)

## Constructors

<a id="E2E_Desktop_ResolvedDesktopOptions__ctor_"></a>
<a id="E2E_Desktop_ResolvedDesktopOptions__ctor_System_Boolean_System_Boolean_System_Int32_System_Int32_System_Boolean_"></a>

### ResolvedDesktopOptions(bool, bool, int, int, bool)


```csharp
public ResolvedDesktopOptions(bool InteractiveOnly, bool PhysicalInput, int SettleMs, int MaxDepth, bool Attach = false)
```


The options with defaults applied, checked once at config load. Port of upstream's `ResolvedDesktopOptions`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `InteractiveOnly` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) |  |
| `PhysicalInput` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) |  |
| `SettleMs` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |
| `MaxDepth` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |
| `Attach` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) |  |

## Properties

<a id="E2E_Desktop_ResolvedDesktopOptions_Attach_"></a>
<a id="E2E_Desktop_ResolvedDesktopOptions_Attach"></a>

### Attach


```csharp
public bool Attach { get; init; }
```


**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Desktop_ResolvedDesktopOptions_InteractiveOnly_"></a>
<a id="E2E_Desktop_ResolvedDesktopOptions_InteractiveOnly"></a>

### InteractiveOnly


```csharp
public bool InteractiveOnly { get; init; }
```


**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Desktop_ResolvedDesktopOptions_MaxDepth_"></a>
<a id="E2E_Desktop_ResolvedDesktopOptions_MaxDepth"></a>

### MaxDepth


```csharp
public int MaxDepth { get; init; }
```


**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Desktop_ResolvedDesktopOptions_PhysicalInput_"></a>
<a id="E2E_Desktop_ResolvedDesktopOptions_PhysicalInput"></a>

### PhysicalInput


```csharp
public bool PhysicalInput { get; init; }
```


**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Desktop_ResolvedDesktopOptions_SettleMs_"></a>
<a id="E2E_Desktop_ResolvedDesktopOptions_SettleMs"></a>

### SettleMs


```csharp
public int SettleMs { get; init; }
```


**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)
