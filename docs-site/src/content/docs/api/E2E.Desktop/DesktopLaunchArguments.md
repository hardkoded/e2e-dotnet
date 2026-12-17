---
title: "DesktopLaunchArguments"
description: "A desktop target's app.launchArguments: the shape check at config load, and the object form spelled as macOS user defaults (upstream's desktop/src/launch-arg..."
editUrl: false
prev: false
next: false
sidebar:
  label: "DesktopLaunchArguments"
  hidden: true
---

<a id="E2E_Desktop_DesktopLaunchArguments"></a>

Namespace: [E2E.Desktop](/api/E2E.Desktop/)


```csharp
public static class DesktopLaunchArguments
```


A desktop target's `app.launchArguments`: the shape check at config load, and the object form spelled as macOS user defaults (upstream's
`desktop/src/launch-arguments.ts`: `checkLaunchArguments`, `appleUserDefaults`, `launchArgumentList`). .NET-only holder name: C# has no free functions.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/obj/Release/net10.0/System.Text.RegularExpressions.Generator/System.Text.RegularExpressions.Generator.RegexGenerator/RegexGenerator.g.cs)

## Methods

<a id="E2E_Desktop_DesktopLaunchArguments_AppleUserDefaults_"></a>
<a id="E2E_Desktop_DesktopLaunchArguments_AppleUserDefaults_E2E_Desktop_ResolvedLaunchArguments_"></a>

### AppleUserDefaults(ResolvedLaunchArguments)


```csharp
public static IReadOnlyList<string> AppleUserDefaults(ResolvedLaunchArguments launchArguments)
```


Launch arguments as Apple process arguments. A list stays as it is. An object becomes `-name value` for each entry, as
`NSUserDefaults` reads it: `YES` or `NO` for a boolean, an old-style plist array for a list, and a quoted plist string for a
value the parser would otherwise misread, such as `(draft)` or `-1`. Upstream's `appleUserDefaults`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `launchArguments` | [ResolvedLaunchArguments](/api/E2E.Desktop/ResolvedLaunchArguments/) |  |

**Returns:** [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Desktop_DesktopLaunchArguments_CheckLaunchArguments_"></a>
<a id="E2E_Desktop_DesktopLaunchArguments_CheckLaunchArguments_System_String_System_Collections_Generic_IReadOnlyList_System_String__System_Collections_Generic_IReadOnlyDictionary_System_String_System_Nullable_E2E_LaunchArgumentValue___"></a>

### `CheckLaunchArguments(string, IReadOnlyList<string>?, IReadOnlyDictionary<string, LaunchArgumentValue?>?)`


```csharp
public static ResolvedLaunchArguments? CheckLaunchArguments(string label, IReadOnlyList<string>? list, IReadOnlyDictionary<string, LaunchArgumentValue?>? values)
```


Checks launch arguments as declared in code: a list of strings, or an object of argument name (non-empty, no leading dash, no control characters, no
whitespace but spaces inside it) to string, finite number below 2^53 in magnitude, boolean, or list of strings, none holding a NUL character. A
null value is the entry left out. A malformed one fails with `INVALID_CONFIG`. Declaring both `list` and `values` is refused: .NET-only, since upstream's
one property holds one form.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `label` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `list` | [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1) |  |
| `values` | [IReadOnlyDictionary&lt;string, LaunchArgumentValue?&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2) |  |

**Returns:** [ResolvedLaunchArguments](/api/E2E.Desktop/ResolvedLaunchArguments/)

<a id="E2E_Desktop_DesktopLaunchArguments_LaunchArgumentList_"></a>
<a id="E2E_Desktop_DesktopLaunchArguments_LaunchArgumentList_E2E_Engine_EngineAppInfo_"></a>

### LaunchArgumentList(EngineAppInfo)


```csharp
public static IReadOnlyList<string> LaunchArgumentList(EngineAppInfo app)
```


The process arguments of a macOS launch: upstream's `launchArgumentList(app, 'macos')`. .NET-only overload, kept for callers that drive a Mac.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `app` | [EngineAppInfo](/api/E2E.Engine/EngineAppInfo/) |  |

**Returns:** [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Desktop_DesktopLaunchArguments_LaunchArgumentList_E2E_Engine_EngineAppInfo_System_String_"></a>

### LaunchArgumentList(EngineAppInfo, string)


```csharp
public static IReadOnlyList<string> LaunchArgumentList(EngineAppInfo app, string platform)
```


The process arguments of a launch on `platform`: the target's list as it is, and on macOS its object spelled as Apple
user defaults (`-name value`), as `NSUserDefaults` reads them. An object on Windows is `INVALID_CONFIG`, which has no such
reader. Upstream's `launchArgumentList`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `app` | [EngineAppInfo](/api/E2E.Engine/EngineAppInfo/) |  |
| `platform` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)
