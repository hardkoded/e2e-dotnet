---
title: "MobileAppOpenOptions"
description: "What App.OpenAsync(options) takes on a device. A fresh launch of the pinned app carries the target's app.launchArguments and app.permissions unless these rep..."
editUrl: false
prev: false
next: false
sidebar:
  label: "MobileAppOpenOptions"
  hidden: true
---

<a id="E2E_Mobile_MobileAppOpenOptions"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public record MobileAppOpenOptions : AppOpenOptions, IEquatable<AppOpenOptions>, IEquatable<MobileAppOpenOptions>
```


What `App.OpenAsync(options)` takes on a device. A fresh launch of the pinned app carries the target's
`app.launchArguments` and `app.permissions` unless these replace them. Upstream's `MobileAppOpenOptions` (`mobile/fixtures.ts`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [AppOpenOptions](/api/E2E/AppOpenOptions/)

**Implements:** [IEquatable&lt;AppOpenOptions&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [IEquatable&lt;MobileAppOpenOptions&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/MobileFixtures.cs)

## Properties

<a id="E2E_Mobile_MobileAppOpenOptions_AllPermissions_"></a>
<a id="E2E_Mobile_MobileAppOpenOptions_AllPermissions"></a>

### AllPermissions


```csharp
public bool AllPermissions { get; init; }
```


Grants every permission before a fresh launch, in one agent-device `all` grant.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Mobile_MobileAppOpenOptions_App_"></a>
<a id="E2E_Mobile_MobileAppOpenOptions_App"></a>

### App


```csharp
public string? App { get; init; }
```


Open this installed app by bundle id, package, or display name for this call only.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_MobileAppOpenOptions_LaunchArgumentValues_"></a>
<a id="E2E_Mobile_MobileAppOpenOptions_LaunchArgumentValues"></a>

### LaunchArgumentValues


```csharp
public IReadOnlyDictionary<string, LaunchArgumentValue?>? LaunchArgumentValues { get; init; }
```


Arguments a fresh launch hands the app, as an object of argument name to value. Upstream's `launchArguments` object form.

**Value:** [IReadOnlyDictionary&lt;string, LaunchArgumentValue?&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

<a id="E2E_Mobile_MobileAppOpenOptions_LaunchArguments_"></a>
<a id="E2E_Mobile_MobileAppOpenOptions_LaunchArguments"></a>

### LaunchArguments


```csharp
public IReadOnlyList<string>? LaunchArguments { get; init; }
```


Arguments a fresh launch hands the app: its process arguments on iOS, `am start` arguments on Android.

**Value:** [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Mobile_MobileAppOpenOptions_Permissions_"></a>
<a id="E2E_Mobile_MobileAppOpenOptions_Permissions"></a>

### Permissions


```csharp
public IReadOnlyDictionary<DevicePermission, PermissionState>? Permissions { get; init; }
```


Permissions the app holds before a fresh launch, each granted, denied, or reset.

**Value:** [IReadOnlyDictionary&lt;DevicePermission, PermissionState&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)
