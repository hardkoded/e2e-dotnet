---
title: "ReleasedClipboard"
description: "What ReleaseClipboardAsync(uint) answers: whether the clipboard went back. Never what it holds."
editUrl: false
prev: false
next: false
sidebar:
  label: "ReleasedClipboard"
  hidden: true
---

<a id="E2E_Desktop_ReleasedClipboard"></a>

Namespace: [E2E.Desktop](/api/E2E.Desktop/)


```csharp
public sealed record ReleasedClipboard : IEquatable<ReleasedClipboard>
```


What [ReleaseClipboardAsync(uint)](/api/E2E.Desktop/IDesktopDriver/#E2E_Desktop_IDesktopDriver_ReleaseClipboardAsync_System_UInt32_) answers: whether the clipboard went back. Never what it holds.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;ReleasedClipboard&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/DesktopDriver.cs)

## Constructors

<a id="E2E_Desktop_ReleasedClipboard__ctor_"></a>
<a id="E2E_Desktop_ReleasedClipboard__ctor_System_Boolean_"></a>

### ReleasedClipboard(bool)


```csharp
public ReleasedClipboard(bool Restored)
```


What [ReleaseClipboardAsync(uint)](/api/E2E.Desktop/IDesktopDriver/#E2E_Desktop_IDesktopDriver_ReleaseClipboardAsync_System_UInt32_) answers: whether the clipboard went back. Never what it holds.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Restored` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) |  |

## Properties

<a id="E2E_Desktop_ReleasedClipboard_Restored_"></a>
<a id="E2E_Desktop_ReleasedClipboard_Restored"></a>

### Restored


```csharp
public bool Restored { get; init; }
```


**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)
