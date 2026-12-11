---
title: "OpenWindow"
description: "One open window of the app under test, as the desktop fixture's window handles read it. Upstream's OpenWindow."
editUrl: false
prev: false
next: false
sidebar:
  label: "OpenWindow"
  hidden: true
---

<a id="E2E_Desktop_OpenWindow"></a>

Namespace: [E2E.Desktop](/api/E2E.Desktop/)


```csharp
public sealed record OpenWindow : IEquatable<OpenWindow>
```


One open window of the app under test, as the `desktop` fixture's window handles read it. Upstream's `OpenWindow`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;OpenWindow&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/DesktopSurface.cs)

## Constructors

<a id="E2E_Desktop_OpenWindow__ctor_"></a>
<a id="E2E_Desktop_OpenWindow__ctor_System_String_System_String_System_Boolean_System_Boolean_"></a>

### OpenWindow(string, string, bool, bool)


```csharp
public OpenWindow(string Id, string Title, bool Active, bool Readable)
```


One open window of the app under test, as the `desktop` fixture's window handles read it. Upstream's `OpenWindow`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Id` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The window server's id of the window, valid while the window stays open. |
| `Title` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The window's title. |
| `Active` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) | Whether it is the active window, the one a call that names no screen reads. |
| `Readable` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) | Whether it is a window of the app's own that accessibility reads: not a dialog macOS put over the app, nor one only the window server lists. |

## Properties

<a id="E2E_Desktop_OpenWindow_Active_"></a>
<a id="E2E_Desktop_OpenWindow_Active"></a>

### Active


```csharp
public bool Active { get; init; }
```


Whether it is the active window, the one a call that names no screen reads.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Desktop_OpenWindow_Id_"></a>
<a id="E2E_Desktop_OpenWindow_Id"></a>

### Id


```csharp
public string Id { get; init; }
```


The window server's id of the window, valid while the window stays open.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Desktop_OpenWindow_Readable_"></a>
<a id="E2E_Desktop_OpenWindow_Readable"></a>

### Readable


```csharp
public bool Readable { get; init; }
```


Whether it is a window of the app's own that accessibility reads: not a dialog macOS put over the app, nor one only the window server lists.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Desktop_OpenWindow_Title_"></a>
<a id="E2E_Desktop_OpenWindow_Title"></a>

### Title


```csharp
public string Title { get; init; }
```


The window's title.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
