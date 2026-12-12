---
title: "DesktopOptionsResolver"
description: ".NET-only holder name (C# has no free functions): upstream's resolveOptions, hostPlatform, unsupportedPlatform and requireSupportedOS in options.ts. Upstream..."
editUrl: false
prev: false
next: false
sidebar:
  label: "DesktopOptionsResolver"
  hidden: true
---

<a id="E2E_Desktop_DesktopOptionsResolver"></a>

Namespace: [E2E.Desktop](/api/E2E.Desktop/)


```csharp
public static class DesktopOptionsResolver
```


.NET-only holder name (C# has no free functions): upstream's `resolveOptions`, `hostPlatform`, `unsupportedPlatform` and
`requireSupportedOS` in `options.ts`. Upstream's `DesktopPlatform` union is the strings `macos` and `windows`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/DesktopOptions.cs)

## Methods

<a id="E2E_Desktop_DesktopOptionsResolver_HostPlatform_"></a>
<a id="E2E_Desktop_DesktopOptionsResolver_HostPlatform"></a>

### HostPlatform()


```csharp
public static string? HostPlatform()
```


The OS the engine drives on this machine, or `null` on one the native driver is not built for. Upstream's `hostPlatform`.

**Returns:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Desktop_DesktopOptionsResolver_RequireSupportedOS_"></a>
<a id="E2E_Desktop_DesktopOptionsResolver_RequireSupportedOS"></a>

### RequireSupportedOS()


```csharp
public static void RequireSupportedOS()
```


Fails with `UNSUPPORTED_CAPABILITY` on any OS but macOS and Windows, the ones the native driver is built for. Upstream's `requireSupportedOS`.

<a id="E2E_Desktop_DesktopOptionsResolver_Resolve_"></a>
<a id="E2E_Desktop_DesktopOptionsResolver_Resolve_E2E_Desktop_DesktopOptions_"></a>

### Resolve(DesktopOptions?)


```csharp
public static ResolvedDesktopOptions Resolve(DesktopOptions? options)
```


Checks the option bag the way every config option is checked: a wrong value fails the config load. Upstream's `resolveOptions`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [DesktopOptions](/api/E2E.Desktop/DesktopOptions/) |  |

**Returns:** [ResolvedDesktopOptions](/api/E2E.Desktop/ResolvedDesktopOptions/)

<a id="E2E_Desktop_DesktopOptionsResolver_UnsupportedPlatform_"></a>
<a id="E2E_Desktop_DesktopOptionsResolver_UnsupportedPlatform"></a>

### UnsupportedPlatform()


```csharp
public static string UnsupportedPlatform()
```


Why the engine refuses this machine: the native driver is built for macOS and Windows only. Upstream's `unsupportedPlatform`.

**Returns:** [string](https://learn.microsoft.com/dotnet/api/system.string)
