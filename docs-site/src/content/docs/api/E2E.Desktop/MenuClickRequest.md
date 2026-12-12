---
title: "MenuClickRequest"
description: "The options of MenuClickAsync(MenuClickRequest)."
editUrl: false
prev: false
next: false
sidebar:
  label: "MenuClickRequest"
  hidden: true
---

<a id="E2E_Desktop_MenuClickRequest"></a>

Namespace: [E2E.Desktop](/api/E2E.Desktop/)


```csharp
public sealed record MenuClickRequest : IEquatable<MenuClickRequest>
```


The options of [MenuClickAsync(MenuClickRequest)](/api/E2E.Desktop/IDesktopDriver/#E2E_Desktop_IDesktopDriver_MenuClickAsync_E2E_Desktop_MenuClickRequest_).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;MenuClickRequest&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/DesktopDriver.cs)

## Constructors

<a id="E2E_Desktop_MenuClickRequest__ctor_"></a>
<a id="E2E_Desktop_MenuClickRequest__ctor_System_Int32_System_Collections_Generic_IReadOnlyList_System_String__System_Collections_Generic_IReadOnlyList_System_Collections_Generic_IReadOnlyList_System_String___System_Nullable_System_UInt32__System_Int32_"></a>

### `MenuClickRequest(int, IReadOnlyList<string>, IReadOnlyList<IReadOnlyList<string>>, uint?, int)`


```csharp
public MenuClickRequest(int Pid, IReadOnlyList<string> Path, IReadOnlyList<IReadOnlyList<string>> Titles, uint? InputId, int TimeoutMs)
```


The options of [MenuClickAsync(MenuClickRequest)](/api/E2E.Desktop/IDesktopDriver/#E2E_Desktop_IDesktopDriver_MenuClickAsync_E2E_Desktop_MenuClickRequest_).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Pid` | [int](https://learn.microsoft.com/dotnet/api/system.int32) | The process whose menu item is pressed. |
| `Path` | [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1) | One title per level from the menu bar down, each matched exactly: `["File", "Save"]`. |
| `Titles` | [IReadOnlyList&lt;IReadOnlyList&lt;string&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1) | Per level of `Path`, the titles of every item the caller read there; a level that reads otherwise now is refused. |
| `InputId` | [uint?](https://learn.microsoft.com/dotnet/api/system.uint32) | Names this press, so [CancelInput(uint)](/api/E2E.Desktop/IDesktopDriver/#E2E_Desktop_IDesktopDriver_CancelInput_System_UInt32_) can stop it before the item is pressed. |
| `TimeoutMs` | [int](https://learn.microsoft.com/dotnet/api/system.int32) | How long the press may take. |

## Properties

<a id="E2E_Desktop_MenuClickRequest_InputId_"></a>
<a id="E2E_Desktop_MenuClickRequest_InputId"></a>

### InputId


```csharp
public uint? InputId { get; init; }
```


Names this press, so [CancelInput(uint)](/api/E2E.Desktop/IDesktopDriver/#E2E_Desktop_IDesktopDriver_CancelInput_System_UInt32_) can stop it before the item is pressed.

**Value:** [uint?](https://learn.microsoft.com/dotnet/api/system.uint32)

<a id="E2E_Desktop_MenuClickRequest_Path_"></a>
<a id="E2E_Desktop_MenuClickRequest_Path"></a>

### Path


```csharp
public IReadOnlyList<string> Path { get; init; }
```


One title per level from the menu bar down, each matched exactly: `["File", "Save"]`.

**Value:** [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Desktop_MenuClickRequest_Pid_"></a>
<a id="E2E_Desktop_MenuClickRequest_Pid"></a>

### Pid


```csharp
public int Pid { get; init; }
```


The process whose menu item is pressed.

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Desktop_MenuClickRequest_TimeoutMs_"></a>
<a id="E2E_Desktop_MenuClickRequest_TimeoutMs"></a>

### TimeoutMs


```csharp
public int TimeoutMs { get; init; }
```


How long the press may take.

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Desktop_MenuClickRequest_Titles_"></a>
<a id="E2E_Desktop_MenuClickRequest_Titles"></a>

### Titles


```csharp
public IReadOnlyList<IReadOnlyList<string>> Titles { get; init; }
```


Per level of `Path`, the titles of every item the caller read there; a level that reads otherwise now is refused.

**Value:** [IReadOnlyList&lt;IReadOnlyList&lt;string&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)
