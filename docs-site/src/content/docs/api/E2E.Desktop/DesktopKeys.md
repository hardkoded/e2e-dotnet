---
title: "DesktopKeys"
description: "The contract's press grammar spelled as a native driver key combo. .NET-only holder name: upstream's toCombo and its tables in keys.ts."
editUrl: false
prev: false
next: false
sidebar:
  label: "DesktopKeys"
  hidden: true
---

<a id="E2E_Desktop_DesktopKeys"></a>

Namespace: [E2E.Desktop](/api/E2E.Desktop/)


```csharp
public static class DesktopKeys
```


The contract's `press` grammar spelled as a native driver key combo. .NET-only holder name: upstream's `toCombo` and its tables in
`keys.ts`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/obj/Release/net10.0/System.Text.RegularExpressions.Generator/System.Text.RegularExpressions.Generator.RegexGenerator/RegexGenerator.g.cs)

## Methods

<a id="E2E_Desktop_DesktopKeys_ToCombo_"></a>
<a id="E2E_Desktop_DesktopKeys_ToCombo_System_String_"></a>

### ToCombo(string)


```csharp
public static string ToCombo(string key)
```


The combo for macOS: upstream's `toCombo(key, 'macos')`. .NET-only overload, kept for callers that drive a Mac.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `key` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Desktop_DesktopKeys_ToCombo_System_String_System_String_"></a>

### ToCombo(string, string)


```csharp
public static string ToCombo(string key, string platform)
```


The combo the driver's `press` takes for one contract key on `platform`: `Enter` is `return`,
`ControlOrMeta+a` is `cmd+a` on a Mac and `ctrl+a` on Windows. A key the driver has no name for is
`UNSUPPORTED_CAPABILITY`, and so is `+`, which its combo syntax uses as the separator, and a shortcut it refuses. Upstream's
`toCombo`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `key` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `platform` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [string](https://learn.microsoft.com/dotnet/api/system.string)
