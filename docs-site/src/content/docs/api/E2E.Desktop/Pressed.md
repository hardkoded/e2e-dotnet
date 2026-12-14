---
title: "Pressed"
description: "What PressAsync(PressRequest) answers. Upstream's Pressed."
editUrl: false
prev: false
next: false
sidebar:
  label: "Pressed"
  hidden: true
---

<a id="E2E_Desktop_Pressed"></a>

Namespace: [E2E.Desktop](/api/E2E.Desktop/)


```csharp
public sealed record Pressed : IEquatable<Pressed>
```


What [PressAsync(PressRequest)](/api/E2E.Desktop/IDesktopDriver/#E2E_Desktop_IDesktopDriver_PressAsync_E2E_Desktop_PressRequest_) answers. Upstream's `Pressed`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;Pressed&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/DesktopDriver.cs)

## Constructors

<a id="E2E_Desktop_Pressed__ctor_"></a>
<a id="E2E_Desktop_Pressed__ctor_System_String_"></a>

### Pressed(string?)


```csharp
public Pressed(string? Copied = null)
```


What [PressAsync(PressRequest)](/api/E2E.Desktop/IDesktopDriver/#E2E_Desktop_IDesktopDriver_PressAsync_E2E_Desktop_PressRequest_) answers. Upstream's `Pressed`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Copied` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The text a Copy or Cut into an app in the background took through accessibility. It is never put on the system clipboard: the session keeps it for its next Paste. |

## Properties

<a id="E2E_Desktop_Pressed_Copied_"></a>
<a id="E2E_Desktop_Pressed_Copied"></a>

### Copied


```csharp
public string? Copied { get; init; }
```


The text a Copy or Cut into an app in the background took through accessibility. It is never put on the system clipboard: the session
keeps it for its next Paste.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
