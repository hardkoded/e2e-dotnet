---
title: "RawWindow"
description: "One window of a process, as listWindows answers. Port of upstream's RawWindow."
editUrl: false
prev: false
next: false
sidebar:
  label: "RawWindow"
  hidden: true
---

<a id="E2E_Desktop_RawWindow"></a>

Namespace: [E2E.Desktop](/api/E2E.Desktop/)


```csharp
public sealed record RawWindow : IEquatable<RawWindow>
```


One window of a process, as `listWindows` answers. Port of upstream's `RawWindow`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;RawWindow&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/DesktopDriver.cs)

## Properties

<a id="E2E_Desktop_RawWindow_Accessible_"></a>
<a id="E2E_Desktop_RawWindow_Accessible"></a>

### Accessible


```csharp
public bool? Accessible { get; init; }
```


**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Desktop_RawWindow_Bounds_"></a>
<a id="E2E_Desktop_RawWindow_Bounds"></a>

### Bounds


```csharp
public Rect? Bounds { get; init; }
```


**Value:** `Rect?`

<a id="E2E_Desktop_RawWindow_Id_"></a>
<a id="E2E_Desktop_RawWindow_Id"></a>

### Id


```csharp
public required string Id { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Desktop_RawWindow_IsFocused_"></a>
<a id="E2E_Desktop_RawWindow_IsFocused"></a>

### IsFocused


```csharp
public bool? IsFocused { get; init; }
```


**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Desktop_RawWindow_IsMain_"></a>
<a id="E2E_Desktop_RawWindow_IsMain"></a>

### IsMain


```csharp
public bool? IsMain { get; init; }
```


**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Desktop_RawWindow_Minimized_"></a>
<a id="E2E_Desktop_RawWindow_Minimized"></a>

### Minimized


```csharp
public bool? Minimized { get; init; }
```


**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Desktop_RawWindow_Pid_"></a>
<a id="E2E_Desktop_RawWindow_Pid"></a>

### Pid


```csharp
public int? Pid { get; init; }
```


**Value:** [int?](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Desktop_RawWindow_SheetFocused_"></a>
<a id="E2E_Desktop_RawWindow_SheetFocused"></a>

### SheetFocused


```csharp
public bool? SheetFocused { get; init; }
```


**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Desktop_RawWindow_SheetId_"></a>
<a id="E2E_Desktop_RawWindow_SheetId"></a>

### SheetId


```csharp
public string? SheetId { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Desktop_RawWindow_System_"></a>
<a id="E2E_Desktop_RawWindow_System"></a>

### System


```csharp
public bool? System { get; init; }
```


A dialog macOS itself adds to the app's windows, which a test never means by default.

**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Desktop_RawWindow_Title_"></a>
<a id="E2E_Desktop_RawWindow_Title"></a>

### Title


```csharp
public string? Title { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Desktop_RawWindow_Visible_"></a>
<a id="E2E_Desktop_RawWindow_Visible"></a>

### Visible


```csharp
public bool? Visible { get; init; }
```


**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)
