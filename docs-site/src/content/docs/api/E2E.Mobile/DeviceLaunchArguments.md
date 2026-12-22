---
title: "DeviceLaunchArguments"
description: "What a device does with launch arguments (upstream's mobile/src/launch-arguments.ts: launchArgumentsForOpen, assertLaunchArgumentsFor, launchArgumentList, ch..."
editUrl: false
prev: false
next: false
sidebar:
  label: "DeviceLaunchArguments"
  hidden: true
---

<a id="E2E_Mobile_DeviceLaunchArguments"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public static class DeviceLaunchArguments
```


What a device does with launch arguments (upstream's `mobile/src/launch-arguments.ts`: `launchArgumentsForOpen`,
`assertLaunchArgumentsFor`, `launchArgumentList`, `checkLaunchArguments`, `appleUserDefaults`). .NET-only holder name: C# has no free functions.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/DeviceLaunchArguments.cs)

## Methods

<a id="E2E_Mobile_DeviceLaunchArguments_AppleUserDefaults_"></a>
<a id="E2E_Mobile_DeviceLaunchArguments_AppleUserDefaults_E2E_Mobile_ResolvedLaunchArguments_"></a>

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
| `launchArguments` | [ResolvedLaunchArguments](/api/E2E.Mobile/ResolvedLaunchArguments/) |  |

**Returns:** [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Mobile_DeviceLaunchArguments_AssertLaunchArgumentsFor_"></a>
<a id="E2E_Mobile_DeviceLaunchArguments_AssertLaunchArgumentsFor_E2E_Mobile_MobilePlatform_System_String_E2E_Mobile_ResolvedLaunchArguments_System_String_"></a>

### AssertLaunchArgumentsFor(MobilePlatform, string, ResolvedLaunchArguments?, string)


```csharp
public static void AssertLaunchArgumentsFor(MobilePlatform platform, string label, ResolvedLaunchArguments? launchArguments, string code = "INVALID_CONFIG")
```


Refuses an object Android cannot carry as declared: one of Apple's arguments, or a list `am start` would read back changed.
`--esa` splits its value on every comma and keeps a backslash before one, so an item holds no comma and ends in no backslash; an empty
value arrives as one empty item, so neither the list nor an item is empty. Upstream's `assertLaunchArgumentsFor`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `platform` | [MobilePlatform](/api/E2E.Mobile/MobilePlatform/) |  |
| `label` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `launchArguments` | [ResolvedLaunchArguments](/api/E2E.Mobile/ResolvedLaunchArguments/) |  |
| `code` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

<a id="E2E_Mobile_DeviceLaunchArguments_CheckLaunchArguments_"></a>
<a id="E2E_Mobile_DeviceLaunchArguments_CheckLaunchArguments_System_String_System_Collections_Generic_IReadOnlyList_System_String__System_Collections_Generic_IReadOnlyDictionary_System_String_System_Nullable_E2E_LaunchArgumentValue___System_String_"></a>

### `CheckLaunchArguments(string, IReadOnlyList<string>?, IReadOnlyDictionary<string, LaunchArgumentValue?>?, string)`


```csharp
public static ResolvedLaunchArguments? CheckLaunchArguments(string label, IReadOnlyList<string>? list, IReadOnlyDictionary<string, LaunchArgumentValue?>? values, string code = "INVALID_CONFIG")
```


Checks launch arguments as declared in code: a list of strings, or an object of argument name (non-empty, no leading dash, no control characters, no
whitespace but spaces inside it) to string, finite number below 2^53 in magnitude, boolean, or list of strings, none holding a NUL character. A
null value is the entry left out. `code` picks the error: a target's config fails with `INVALID_CONFIG`, a test's own
launch with `INVALID_ARGUMENT`. Declaring both `list` and `values` is refused: .NET-only, since upstream's
one property holds one form.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `label` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `list` | [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1) |  |
| `values` | [IReadOnlyDictionary&lt;string, LaunchArgumentValue?&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2) |  |
| `code` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [ResolvedLaunchArguments](/api/E2E.Mobile/ResolvedLaunchArguments/)

<a id="E2E_Mobile_DeviceLaunchArguments_LaunchArgumentList_"></a>
<a id="E2E_Mobile_DeviceLaunchArguments_LaunchArgumentList_E2E_Mobile_MobilePlatform_E2E_Mobile_ResolvedLaunchArguments_"></a>

### LaunchArgumentList(MobilePlatform, ResolvedLaunchArguments?)


```csharp
public static IReadOnlyList<string>? LaunchArgumentList(MobilePlatform platform, ResolvedLaunchArguments? launchArguments)
```


The process arguments of a launch on `platform`; null for none. Upstream's `launchArgumentList`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `platform` | [MobilePlatform](/api/E2E.Mobile/MobilePlatform/) |  |
| `launchArguments` | [ResolvedLaunchArguments](/api/E2E.Mobile/ResolvedLaunchArguments/) |  |

**Returns:** [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Mobile_DeviceLaunchArguments_LaunchArgumentsForOpen_"></a>
<a id="E2E_Mobile_DeviceLaunchArguments_LaunchArgumentsForOpen_E2E_Mobile_MobilePlatform_System_Collections_Generic_IReadOnlyList_System_String__System_Collections_Generic_IReadOnlyDictionary_System_String_System_Nullable_E2E_LaunchArgumentValue___"></a>

### `LaunchArgumentsForOpen(MobilePlatform, IReadOnlyList<string>?, IReadOnlyDictionary<string, LaunchArgumentValue?>?)`


```csharp
public static ResolvedLaunchArguments? LaunchArgumentsForOpen(MobilePlatform platform, IReadOnlyList<string>? list, IReadOnlyDictionary<string, LaunchArgumentValue?>? values)
```


The launch arguments of one `app.open`: checked as declared, and against the platform. A test's own launch fails with
`INVALID_ARGUMENT`. Upstream's `launchArgumentsForOpen`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `platform` | [MobilePlatform](/api/E2E.Mobile/MobilePlatform/) |  |
| `list` | [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1) |  |
| `values` | [IReadOnlyDictionary&lt;string, LaunchArgumentValue?&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2) |  |

**Returns:** [ResolvedLaunchArguments](/api/E2E.Mobile/ResolvedLaunchArguments/)
