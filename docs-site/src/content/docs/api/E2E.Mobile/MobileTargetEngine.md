---
title: "MobileTargetEngine"
description: "Builds the MobileEngineAdapter of an ios or android config target, for e2e explore and e2e mcp. There is no upstream counterpart: upstream's config holds a l..."
editUrl: false
prev: false
next: false
sidebar:
  label: "MobileTargetEngine"
  hidden: true
---

<a id="E2E_Mobile_MobileTargetEngine"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public static class MobileTargetEngine
```


Builds the [MobileEngineAdapter](/api/E2E.Mobile/MobileEngineAdapter/) of an `ios` or `android` config target, for `e2e explore` and `e2e mcp`.
There is no upstream counterpart: upstream's config holds a live engine handle, provider included. The target's platform and its
`app.bundleId` or `app.appPath` decide the engine, as for the NUnit and xUnit adapters; `E2E_MOBILE_DEVICE` names the
simulator or emulator, and `E2E_MOBILE_PROVIDER` names a hosted provider, which the host supplies. The engine leases the hosted
device when its session opens and releases it when the session closes.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/MobileTargetEngine.cs)

## Methods

<a id="E2E_Mobile_MobileTargetEngine_Create_"></a>
<a id="E2E_Mobile_MobileTargetEngine_Create_E2E_TargetConfig_"></a>

### Create(TargetConfig)


```csharp
public static MobileEngineAdapter Create(TargetConfig target)
```


Builds the engine of `target`, which drives a local device.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `target` | [TargetConfig](/api/E2E/TargetConfig/) |  |

**Returns:** [MobileEngineAdapter](/api/E2E.Mobile/MobileEngineAdapter/)

**Exceptions**

| Type | Condition |
| --- | --- |
| [ConfigurationException](/api/E2E/ConfigurationException/) | `INVALID_CONFIG`: the platform is not a device, the app is missing, or `E2E_MOBILE_PROVIDER` asks for a hosted device this host has none of. |

<a id="E2E_Mobile_MobileTargetEngine_Create_E2E_TargetConfig_System_Func_System_String_E2E_Mobile_IDeviceProvider__"></a>

### `Create(TargetConfig, Func<string, IDeviceProvider>)`


```csharp
public static MobileEngineAdapter Create(TargetConfig target, Func<string, IDeviceProvider> hostedProvider)
```


Builds the engine of `target`. With `E2E_MOBILE_PROVIDER` set to a name other than `local`,
`hostedProvider` makes that provider, or throws `INVALID_CONFIG` for a name it does not know.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `target` | [TargetConfig](/api/E2E/TargetConfig/) |  |
| `hostedProvider` | [Func&lt;string, IDeviceProvider&gt;](https://learn.microsoft.com/dotnet/api/system.func-2) |  |

**Returns:** [MobileEngineAdapter](/api/E2E.Mobile/MobileEngineAdapter/)

<a id="E2E_Mobile_MobileTargetEngine_DevicePermissionsOf_"></a>
<a id="E2E_Mobile_MobileTargetEngine_DevicePermissionsOf_System_String_System_Collections_Generic_IReadOnlyDictionary_System_String_E2E_AppPermissionState__"></a>

### `DevicePermissionsOf(string, IReadOnlyDictionary<string, AppPermissionState>?)`


```csharp
public static Dictionary<DevicePermission, PermissionState>? DevicePermissionsOf(string targetName, IReadOnlyDictionary<string, AppPermissionState>? permissions)
```


The target's `app.permissions` as the device names them, for [Permissions](/api/E2E.Mobile/MobileAppDeclaration/#E2E_Mobile_MobileAppDeclaration_Permissions). A name agent-device does not know
is `INVALID_CONFIG`, with the nearest one (upstream's `assertPermissions`, which the mobile engine's `validate` runs).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `targetName` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `permissions` | [IReadOnlyDictionary&lt;string, AppPermissionState&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2) |  |

**Returns:** [Dictionary&lt;DevicePermission, PermissionState&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.dictionary-2)

**Exceptions**

| Type | Condition |
| --- | --- |
| [ConfigurationException](/api/E2E/ConfigurationException/) | `INVALID_CONFIG`: a permission name the device does not know. |
