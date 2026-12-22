---
title: "MobileAppDeclaration"
description: "The app a device target tests: an installed app by BundleId, or a build by AppPath. Upstream reads these from the target's app; the port has no target config..."
editUrl: false
prev: false
next: false
sidebar:
  label: "MobileAppDeclaration"
  hidden: true
---

<a id="E2E_Mobile_MobileAppDeclaration"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public sealed record MobileAppDeclaration : IEquatable<MobileAppDeclaration>
```


The app a device target tests: an installed app by [BundleId](#E2E_Mobile_MobileAppDeclaration_BundleId), or a build by [AppPath](#E2E_Mobile_MobileAppDeclaration_AppPath).
Upstream reads these from the target's `app`; the port has no target config for a device yet, so
[App](/api/E2E.Mobile/MobileOptions/#E2E_Mobile_MobileOptions_App) carries them.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;MobileAppDeclaration&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/MobileOptions.cs)

## Properties

<a id="E2E_Mobile_MobileAppDeclaration_AllPermissions_"></a>
<a id="E2E_Mobile_MobileAppDeclaration_AllPermissions"></a>

### AllPermissions


```csharp
public bool AllPermissions { get; init; }
```


`app.permissions: 'all'`: one agent-device `all` grant before every fresh launch, in place of [Permissions](#E2E_Mobile_MobileAppDeclaration_Permissions).
Upstream's `LaunchPermissions` `'all'`.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Mobile_MobileAppDeclaration_AppPath_"></a>
<a id="E2E_Mobile_MobileAppDeclaration_AppPath"></a>

### AppPath


```csharp
public string? AppPath { get; init; }
```


The build the suite installs with `app.install()`, relative to the project root.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_MobileAppDeclaration_BundleId_"></a>
<a id="E2E_Mobile_MobileAppDeclaration_BundleId"></a>

### BundleId


```csharp
public string? BundleId { get; init; }
```


The bundle id, package, or display name `app.open()` launches.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_MobileAppDeclaration_Identity_"></a>
<a id="E2E_Mobile_MobileAppDeclaration_Identity"></a>

### Identity


```csharp
public string? Identity { get; init; }
```


The declared `identity`, which names the pinned app in a screen's location in place of its bundle id. Upstream's `MobileAppDeclaration.identity`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_MobileAppDeclaration_LaunchArgumentValues_"></a>
<a id="E2E_Mobile_MobileAppDeclaration_LaunchArgumentValues"></a>

### LaunchArgumentValues


```csharp
public IReadOnlyDictionary<string, LaunchArgumentValue?>? LaunchArgumentValues { get; init; }
```


Arguments every fresh launch of the app takes, as an object of argument name to value: `NSUserDefaults` arguments on iOS, `am start`
extras of each value's type on Android; see [LaunchArgumentValues](/api/E2E/AppConfig/#E2E_AppConfig_LaunchArgumentValues). At most one of this and [LaunchArguments](#E2E_Mobile_MobileAppDeclaration_LaunchArguments) is set.

**Value:** [IReadOnlyDictionary&lt;string, LaunchArgumentValue?&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

<a id="E2E_Mobile_MobileAppDeclaration_LaunchArguments_"></a>
<a id="E2E_Mobile_MobileAppDeclaration_LaunchArguments"></a>

### LaunchArguments


```csharp
public IReadOnlyList<string>? LaunchArguments { get; init; }
```


Arguments every fresh launch of the app takes: process arguments on iOS, `am start` arguments on Android.

**Value:** [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Mobile_MobileAppDeclaration_LinkBase_"></a>
<a id="E2E_Mobile_MobileAppDeclaration_LinkBase"></a>

### LinkBase


```csharp
public string? LinkBase { get; init; }
```


The link base a path `navigate` opens joins: `app.open("/orders/42")` opens `shopapp://orders/42` under `shopapp://`. Upstream's
`MobileAppDeclaration.linkBase`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_MobileAppDeclaration_Permissions_"></a>
<a id="E2E_Mobile_MobileAppDeclaration_Permissions"></a>

### Permissions


```csharp
public IReadOnlyDictionary<DevicePermission, PermissionState>? Permissions { get; init; }
```


Permissions the app holds before every fresh launch.

**Value:** [IReadOnlyDictionary&lt;DevicePermission, PermissionState&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)
