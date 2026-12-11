---
title: "DesktopLaunchArguments"
description: ".NET-only holder name: upstream's launchArgumentList in launch-arguments.ts."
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


.NET-only holder name: upstream's `launchArgumentList` in `launch-arguments.ts`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/DesktopLaunchArguments.cs)

## Methods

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
