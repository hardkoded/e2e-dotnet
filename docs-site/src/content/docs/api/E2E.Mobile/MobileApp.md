---
title: "MobileApp"
description: "The app of a mobile target: what the engine adds to core's App, read as app.Members<MobileApp>(). Upstream's MobileApp (mobile/fixtures.ts), which extends co..."
editUrl: false
prev: false
next: false
sidebar:
  label: "MobileApp"
  hidden: true
---

<a id="E2E_Mobile_MobileApp"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public sealed class MobileApp
```


The app of a mobile target: what the engine adds to core's `App`, read as `app.Members<MobileApp>()`. Upstream's `MobileApp`
(`mobile/fixtures.ts`), which extends core's `App` with builds; a C# object takes no members at run time.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/MobileFixtures.cs)

## Methods

<a id="E2E_Mobile_MobileApp_InstallAsync_"></a>
<a id="E2E_Mobile_MobileApp_InstallAsync_System_String_E2E_Mobile_InstallAppOptions_"></a>

### InstallAsync(string?, InstallAppOptions?)


```csharp
public Task<InstalledApp> InstallAsync(string? appPath = null, InstallAppOptions? options = null)
```


Installs a build on the device: `appPath`, or the target's `app.appPath`. Upstream's `install`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `appPath` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `options` | [InstallAppOptions](/api/E2E.Mobile/InstallAppOptions/) |  |

**Returns:** [Task&lt;InstalledApp&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Mobile_MobileApp_IsInstalledAsync_"></a>
<a id="E2E_Mobile_MobileApp_IsInstalledAsync_System_String_"></a>

### IsInstalledAsync(string?)


```csharp
public Task<bool> IsInstalledAsync(string? app = null)
```


Whether an app, by bundle id or package, is on the device; without one, the pinned app. Upstream's `isInstalled`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `app` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [Task&lt;bool&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Mobile_MobileApp_UninstallAsync_"></a>
<a id="E2E_Mobile_MobileApp_UninstallAsync_System_String_"></a>

### UninstallAsync(string?)


```csharp
public Task<bool> UninstallAsync(string? app = null)
```


Removes an app, by bundle id or package, from the device; without one, the pinned app. Resolves to whether it was installed. Upstream's `uninstall`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `app` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [Task&lt;bool&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)
