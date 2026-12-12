---
title: "PressRequest"
description: "The options of PressAsync(PressRequest)."
editUrl: false
prev: false
next: false
sidebar:
  label: "PressRequest"
  hidden: true
---

<a id="E2E_Desktop_PressRequest"></a>

Namespace: [E2E.Desktop](/api/E2E.Desktop/)


```csharp
public sealed record PressRequest : IEquatable<PressRequest>
```


The options of [PressAsync(PressRequest)](/api/E2E.Desktop/IDesktopDriver/#E2E_Desktop_IDesktopDriver_PressAsync_E2E_Desktop_PressRequest_).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;PressRequest&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/DesktopDriver.cs)

## Properties

<a id="E2E_Desktop_PressRequest_BackgroundEdits_"></a>
<a id="E2E_Desktop_PressRequest_BackgroundEdits"></a>

### BackgroundEdits


```csharp
public bool? BackgroundEdits { get; init; }
```


Whether Select All, Copy, Cut, and Paste into an app in the background are done on its focused text through accessibility, without
physical input on macOS. The press then answers the text a Copy or Cut took as [Copied](/api/E2E.Desktop/Pressed/#E2E_Desktop_Pressed_Copied), which the caller keeps for a later [Paste](/api/E2E.Desktop/PressRequest/#E2E_Desktop_PressRequest_Paste). Off unless set: a caller that keeps no copied text gets the key. Upstream's `backgroundEdits`.

**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Desktop_PressRequest_ClipboardHolder_"></a>
<a id="E2E_Desktop_PressRequest_ClipboardHolder"></a>

### ClipboardHolder


```csharp
public uint? ClipboardHolder { get; init; }
```


Names the session pressing, an id from [InputId()](/api/E2E.Desktop/IDesktopDriver/#E2E_Desktop_IDesktopDriver_InputId): before a Copy or Cut the general pasteboard is saved, and
[ReleaseClipboardAsync(uint)](/api/E2E.Desktop/IDesktopDriver/#E2E_Desktop_IDesktopDriver_ReleaseClipboardAsync_System_UInt32_) with the same id ends the session's hold, which puts it back when no other session
holds it and nothing but a session's key wrote it since.

**Value:** [uint?](https://learn.microsoft.com/dotnet/api/system.uint32)

<a id="E2E_Desktop_PressRequest_Combo_"></a>
<a id="E2E_Desktop_PressRequest_Combo"></a>

### Combo


```csharp
public required string Combo { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Desktop_PressRequest_FocusedRef_"></a>
<a id="E2E_Desktop_PressRequest_FocusedRef"></a>

### FocusedRef


```csharp
public string? FocusedRef { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Desktop_PressRequest_InputId_"></a>
<a id="E2E_Desktop_PressRequest_InputId"></a>

### InputId


```csharp
public uint? InputId { get; init; }
```


**Value:** [uint?](https://learn.microsoft.com/dotnet/api/system.uint32)

<a id="E2E_Desktop_PressRequest_Paste_"></a>
<a id="E2E_Desktop_PressRequest_Paste"></a>

### Paste


```csharp
public string? Paste { get; init; }
```


The text a Paste into an app in the background inserts: what the session copied last. The system clipboard is never read.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Desktop_PressRequest_Physical_"></a>
<a id="E2E_Desktop_PressRequest_Physical"></a>

### Physical


```csharp
public bool Physical { get; init; }
```


**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Desktop_PressRequest_Pid_"></a>
<a id="E2E_Desktop_PressRequest_Pid"></a>

### Pid


```csharp
public int Pid { get; init; }
```


**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Desktop_PressRequest_TimeoutMs_"></a>
<a id="E2E_Desktop_PressRequest_TimeoutMs"></a>

### TimeoutMs


```csharp
public int TimeoutMs { get; init; }
```


**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Desktop_PressRequest_WindowId_"></a>
<a id="E2E_Desktop_PressRequest_WindowId"></a>

### WindowId


```csharp
public required string WindowId { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
