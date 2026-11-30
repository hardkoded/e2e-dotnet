---
title: "PointerTarget"
description: "The window a point was taken in, which must still take a click at it. Port of upstream's PointerTarget."
editUrl: false
prev: false
next: false
sidebar:
  label: "PointerTarget"
  hidden: true
---

<a id="E2E_Desktop_PointerTarget"></a>

Namespace: [E2E.Desktop](/api/E2E.Desktop/)


```csharp
public sealed record PointerTarget : IEquatable<PointerTarget>
```


The window a point was taken in, which must still take a click at it. Port of upstream's `PointerTarget`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;PointerTarget&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/DesktopDriver.cs)

## Constructors

<a id="E2E_Desktop_PointerTarget__ctor_"></a>
<a id="E2E_Desktop_PointerTarget__ctor_System_Int32_System_String_System_Boolean_System_String_System_Nullable_System_Boolean__"></a>

### PointerTarget(int, string, bool, string?, bool?)


```csharp
public PointerTarget(int Pid, string WindowId, bool Sheet, string? SheetId = null, bool? Content = null)
```


The window a point was taken in, which must still take a click at it. Port of upstream's `PointerTarget`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Pid` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |
| `WindowId` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `Sheet` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) |  |
| `SheetId` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `Content` | [bool?](https://learn.microsoft.com/dotnet/api/system.boolean) |  |

## Properties

<a id="E2E_Desktop_PointerTarget_Content_"></a>
<a id="E2E_Desktop_PointerTarget_Content"></a>

### Content


```csharp
public bool? Content { get; init; }
```


**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Desktop_PointerTarget_Pid_"></a>
<a id="E2E_Desktop_PointerTarget_Pid"></a>

### Pid


```csharp
public int Pid { get; init; }
```


**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Desktop_PointerTarget_Sheet_"></a>
<a id="E2E_Desktop_PointerTarget_Sheet"></a>

### Sheet


```csharp
public bool Sheet { get; init; }
```


**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Desktop_PointerTarget_SheetId_"></a>
<a id="E2E_Desktop_PointerTarget_SheetId"></a>

### SheetId


```csharp
public string? SheetId { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Desktop_PointerTarget_WindowId_"></a>
<a id="E2E_Desktop_PointerTarget_WindowId"></a>

### WindowId


```csharp
public string WindowId { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
