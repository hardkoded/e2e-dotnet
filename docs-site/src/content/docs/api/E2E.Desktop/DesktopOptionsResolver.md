---
title: "DesktopOptionsResolver"
description: ".NET-only holder name (C# has no free functions): upstream's resolveOptions, unsupportedPlatform and requireMacOS in options.ts, and the DesktopPlatform label."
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


.NET-only holder name (C# has no free functions): upstream's `resolveOptions`, `unsupportedPlatform` and `requireMacOS` in
`options.ts`, and the `DesktopPlatform` label.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/DesktopOptions.cs)

## Fields

<a id="E2E_Desktop_DesktopOptionsResolver_Platform"></a>

### Platform


```csharp
public const string Platform = "macos"
```


The desktop operating system the engine drives, as its platform label: macOS only for now. Upstream's `DesktopPlatform`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

## Methods

<a id="E2E_Desktop_DesktopOptionsResolver_RequireMacOS_"></a>
<a id="E2E_Desktop_DesktopOptionsResolver_RequireMacOS"></a>

### RequireMacOS()


```csharp
public static void RequireMacOS()
```


Fails with `UNSUPPORTED_CAPABILITY` on any OS but macOS, the only one the native driver is built for. Upstream's `requireMacOS`.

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


Why the engine refuses this machine: it drives macOS only, and the native driver is built for nothing else. Upstream's `unsupportedPlatform`.

**Returns:** [string](https://learn.microsoft.com/dotnet/api/system.string)
