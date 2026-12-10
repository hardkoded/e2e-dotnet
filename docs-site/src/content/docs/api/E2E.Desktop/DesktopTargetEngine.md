---
title: "DesktopTargetEngine"
description: "Builds the DesktopEngineAdapter of a macos config target, for e2e explore and e2e mcp. There is no upstream counterpart: upstream's config holds a live engin..."
editUrl: false
prev: false
next: false
sidebar:
  label: "DesktopTargetEngine"
  hidden: true
---

<a id="E2E_Desktop_DesktopTargetEngine"></a>

Namespace: [E2E.Desktop](/api/E2E.Desktop/)


```csharp
public static class DesktopTargetEngine
```


Builds the [DesktopEngineAdapter](/api/E2E.Desktop/DesktopEngineAdapter/) of a `macos` config target, for `e2e explore` and `e2e mcp`. There is no upstream
counterpart: upstream's config holds a live engine handle (`desktop()`), and the port's `e2e.config.json` names a platform. The
target's `app.bundleId` and `app.appPath` reach the engine when a session starts, as for any pinned-app target.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/DesktopTargetEngine.cs)

## Methods

<a id="E2E_Desktop_DesktopTargetEngine_Create_"></a>
<a id="E2E_Desktop_DesktopTargetEngine_Create_E2E_TargetConfig_E2E_Desktop_DesktopOptions_"></a>

### Create(TargetConfig, DesktopOptions?)


```csharp
public static DesktopEngineAdapter Create(TargetConfig target, DesktopOptions? options = null)
```


Builds the engine of `target`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `target` | [TargetConfig](/api/E2E/TargetConfig/) |  |
| `options` | [DesktopOptions](/api/E2E.Desktop/DesktopOptions/) |  |

**Returns:** [DesktopEngineAdapter](/api/E2E.Desktop/DesktopEngineAdapter/)

**Exceptions**

| Type | Condition |
| --- | --- |
| [ConfigurationException](/api/E2E/ConfigurationException/) | `INVALID_CONFIG`: the platform is not `macos`, or the app is missing. |
