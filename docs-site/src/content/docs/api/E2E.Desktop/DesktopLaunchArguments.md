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


The process arguments of a launch: the target's list as it is, or its object spelled as Apple user defaults (`-name value`).
Upstream's `launchArgumentList`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `app` | [EngineAppInfo](/api/E2E.Engine/EngineAppInfo/) |  |

**Returns:** [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)
