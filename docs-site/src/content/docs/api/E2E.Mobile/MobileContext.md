---
title: "MobileContext"
description: "The context a MobileEngineAdapter builds for a mobile target: the app on one device, with the deterministic device management of that device flat on it: cont..."
editUrl: false
prev: false
next: false
sidebar:
  label: "MobileContext"
  hidden: true
---

<a id="E2E_Mobile_MobileContext"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public sealed class MobileContext : Context, IAsyncDisposable
```


The context a [MobileEngineAdapter](/api/E2E.Mobile/MobileEngineAdapter/) builds for a mobile target: the app on one device, with the deterministic device management of
that device flat on it: `context.SetLocaleAsync(...)`, `context.HomeAsync()`. [Metadata](#E2E_Mobile_MobileContext_Metadata) names the device. Each call is a
`context.<method>` step. The app's builds are `app.Members<MobileApp>()`, the screen's viewport and selector are
`screen.Members<MobileScreenMembers>()`, the keyboard is `screen.Keyboard`, and app lifecycle is `App.OpenAsync()` and
`App.CloseAsync()`. Upstream's `MobileContext` (`mobile/fixtures.ts`). A contract-v2 mobile handle returns the core
`Context`, whose same device members are `Device` via `context.Members<Device>()` and the deprecated `device` alias.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [Context](/api/E2E/Context/)

**Implements:** [IAsyncDisposable](https://learn.microsoft.com/dotnet/api/system.iasyncdisposable)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/MobileContext.cs)

## Properties

<a id="E2E_Mobile_MobileContext_Metadata_"></a>
<a id="E2E_Mobile_MobileContext_Metadata"></a>

### Metadata


```csharp
public override MobileMetadata Metadata { get; }
```


The device the context drives, read from its bound device on each access. Fails with `INVALID_STATE` once the attempt has ended.

**Value:** [MobileMetadata](/api/E2E.Mobile/MobileMetadata/)

<a id="E2E_Mobile_MobileContext_UnstableRaw_"></a>
<a id="E2E_Mobile_MobileContext_UnstableRaw"></a>

### UnstableRaw


```csharp
public RawDeviceSession UnstableRaw { get; }
```


The raw driver session this test drives, for what the methods here do not cover (upstream's `unstable_raw`). Calls through
[Client](/api/E2E.Mobile/RawDeviceSession/#E2E_Mobile_RawDeviceSession_Client) bypass e2e: they are not steps, so the report and trace leave them out, the agent's cache does
not replay them, their arguments reach the driver unredacted, and nothing waits for the screen to settle after one. Unstable: it
may change or go away in any release. After the worker disposes the session, reading it, or its `Client`, throws `INVALID_STATE`.

**Value:** [RawDeviceSession](/api/E2E.Mobile/RawDeviceSession/)

## Methods

<a id="E2E_Mobile_MobileContext_AlertAsync_"></a>
<a id="E2E_Mobile_MobileContext_AlertAsync_E2E_Mobile_AlertAction_System_Threading_CancellationToken_"></a>

### AlertAsync(AlertAction, CancellationToken)


```csharp
public Task AlertAsync(AlertAction action, CancellationToken cancellationToken = default)
```


Accepts or dismisses the visible system alert.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `action` | [AlertAction](/api/E2E.Mobile/AlertAction/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Mobile_MobileContext_ClearKeychainAsync_"></a>
<a id="E2E_Mobile_MobileContext_ClearKeychainAsync_System_Threading_CancellationToken_"></a>

### ClearKeychainAsync(CancellationToken)


```csharp
public Task ClearKeychainAsync(CancellationToken cancellationToken = default)
```


Resets the simulator's keychain, every app's, since simctl has no per-app reset: what `context.storage.clear()`
leaves behind (a session token, a Firebase sign-in). iOS simulator only. Android is `UNSUPPORTED_CAPABILITY`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Mobile_MobileContext_ClearLocationAsync_"></a>
<a id="E2E_Mobile_MobileContext_ClearLocationAsync_System_Threading_CancellationToken_"></a>

### ClearLocationAsync(CancellationToken)


```csharp
public Task ClearLocationAsync(CancellationToken cancellationToken = default)
```


Turns simulated location off. On Android that is location services off, until the next `SetLocationAsync`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Mobile_MobileContext_ClipboardAsync_"></a>
<a id="E2E_Mobile_MobileContext_ClipboardAsync_System_Threading_CancellationToken_"></a>

### ClipboardAsync(CancellationToken)


```csharp
public Task<string> ClipboardAsync(CancellationToken cancellationToken = default)
```


Reads the clipboard. Fails with `UNSUPPORTED_CAPABILITY` on an Android build with no shell command for the
clipboard service (the Android 16 emulator is one); paste into a field and read the field back instead.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Mobile_MobileContext_EnrollBiometricsAsync_"></a>
<a id="E2E_Mobile_MobileContext_EnrollBiometricsAsync_E2E_Mobile_BiometricSensor_System_Boolean_System_Threading_CancellationToken_"></a>

### EnrollBiometricsAsync(BiometricSensor, bool, CancellationToken)


```csharp
public Task EnrollBiometricsAsync(BiometricSensor sensor, bool enrolled, CancellationToken cancellationToken = default)
```


Enrolls or unenrolls the simulator's Face ID or Touch ID. On Android or a physical iOS device it is
`UNSUPPORTED_CAPABILITY`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `sensor` | [BiometricSensor](/api/E2E.Mobile/BiometricSensor/) |  |
| `enrolled` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Mobile_MobileContext_FoldAsync_"></a>
<a id="E2E_Mobile_MobileContext_FoldAsync_E2E_Mobile_FoldPose_System_Threading_CancellationToken_"></a>

### FoldAsync(FoldPose, CancellationToken)


```csharp
public Task FoldAsync(FoldPose pose, CancellationToken cancellationToken = default)
```


Puts a foldable simulator or emulator in a hinge pose. On the iPhone Duo it resolves once agent-device reads the
angle back from CoreDevice at that pose, typically 10 to 16 seconds later. [Closed](/api/E2E.Mobile/FoldPose/#E2E_Mobile_FoldPose_Closed) lights
the outer display, [HalfOpen](/api/E2E.Mobile/FoldPose/#E2E_Mobile_FoldPose_HalfOpen) (a 130 degree book there) and [Open](/api/E2E.Mobile/FoldPose/#E2E_Mobile_FoldPose_Open)
light the inner one. On a foldable Android emulator (a Pixel Fold profile, or the generic "7.6in Foldable") it
sets the emulator console posture and resolves once the guest commits the matching device state, within a few
seconds. [HalfOpen](/api/E2E.Mobile/FoldPose/#E2E_Mobile_FoldPose_HalfOpen) is the profile's own angle there (90 degrees on the Pixel folds), and a
fold to the cover display dismisses the "Swipe up to continue" lock screen the emulator raises. Either way the app
window changes size, so the next observation reads a new screen. Any device without a hinge is
`UNSUPPORTED_CAPABILITY`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `pose` | [FoldPose](/api/E2E.Mobile/FoldPose/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Mobile_MobileContext_ForegroundAppAsync_"></a>
<a id="E2E_Mobile_MobileContext_ForegroundAppAsync_System_Threading_CancellationToken_"></a>

### ForegroundAppAsync(CancellationToken)


```csharp
public Task<ForegroundApp> ForegroundAppAsync(CancellationToken cancellationToken = default)
```


The app the session is on. iOS answers from the session, not the device, so it names the app the session opened
even after [HomeAsync(CancellationToken)](/api/E2E.Mobile/Device/#E2E_Mobile_Device_HomeAsync_System_Threading_CancellationToken_). Android reads the device's foreground activity.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;ForegroundApp&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Mobile_MobileContext_HomeAsync_"></a>
<a id="E2E_Mobile_MobileContext_HomeAsync_System_Threading_CancellationToken_"></a>

### HomeAsync(CancellationToken)


```csharp
public Task HomeAsync(CancellationToken cancellationToken = default)
```


Sends the device to its home screen.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Mobile_MobileContext_IsLockedAsync_"></a>
<a id="E2E_Mobile_MobileContext_IsLockedAsync_System_Threading_CancellationToken_"></a>

### IsLockedAsync(CancellationToken)


```csharp
public Task<bool> IsLockedAsync(CancellationToken cancellationToken = default)
```


Whether the screen is currently locked, read directly from the device without changing anything on it: Android's
keyguard state on a phone or tablet, SpringBoard's lock state on an iPhone or iPad simulator (the same state
[LockAsync(CancellationToken)](/api/E2E.Mobile/Device/#E2E_Mobile_Device_LockAsync_System_Threading_CancellationToken_) and [UnlockAsync(CancellationToken)](/api/E2E.Mobile/Device/#E2E_Mobile_Device_UnlockAsync_System_Threading_CancellationToken_) wait for). Reads `false` when no lock screen is up,
including an Android device whose screen lock is set to None or an iOS simulator whose display turned off without
locking. Does not count as an action for the transition budget. `UNSUPPORTED_CAPABILITY` on a device
agent-device cannot lock (a physical iPhone or iPad, a TV, a device a provider drives through a backend with no
lock-screen status support, or a daemon older than agent-device 0.21.47), `ENGINE_FAILURE` when the device
cannot report its lock state or reports an unexpected value. Runs on the app session: after
`CloseAppAsync(CancellationToken)` it fails with `APP_NOT_OPEN` until `OpenAppAsync` opens an app.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;bool&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Mobile_MobileContext_LockAsync_"></a>
<a id="E2E_Mobile_MobileContext_LockAsync_System_Threading_CancellationToken_"></a>

### LockAsync(CancellationToken)


```csharp
public Task LockAsync(CancellationToken cancellationToken = default)
```


Locks the screen and completes once the device reports it locked: the sleep key on an Android phone or tablet, the
lock button on an iPhone or iPad simulator. A screen that is already locked stays locked. A lock that asks for a PIN,
pattern, password, or passcode is locked too, but [UnlockAsync(CancellationToken)](/api/E2E.Mobile/Device/#E2E_Mobile_Device_UnlockAsync_System_Threading_CancellationToken_) refuses it, so the device stays locked
until someone unlocks it by hand: use Swipe on Android and no passcode on iOS. `UNSUPPORTED_CAPABILITY` on a
device agent-device cannot lock (a physical iPhone or iPad, a TV, a device a provider drives through a backend that
has no lock command), and on an Android device whose screen lock is set to None, which has no lock screen to show.
Android 11 to 15 do not report that setting, so there the sleep key is sent, the display turns off, and the lock
fails with `ENGINE_FAILURE` after about 5 seconds. Android 10 and older do not report the lock type either, so
a lock or an unlock that would change the state fails with `ENGINE_FAILURE` before any key is sent.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Mobile_MobileContext_PressButtonAsync_"></a>
<a id="E2E_Mobile_MobileContext_PressButtonAsync_E2E_Mobile_HardwareButton_System_Threading_CancellationToken_"></a>

### PressButtonAsync(HardwareButton, CancellationToken)


```csharp
public Task PressButtonAsync(HardwareButton button, CancellationToken cancellationToken = default)
```


Presses one hardware button: [VolumeUp](/api/E2E.Mobile/HardwareButton/#E2E_Mobile_HardwareButton_VolumeUp), [VolumeDown](/api/E2E.Mobile/HardwareButton/#E2E_Mobile_HardwareButton_VolumeDown), or
[Power](/api/E2E.Mobile/HardwareButton/#E2E_Mobile_HardwareButton_Power). An Android emulator or phone takes all three, and a physical iPhone or iPad the volume
buttons; an iOS simulator, an Android TV, and any other device or button is `UNSUPPORTED_CAPABILITY`. A value outside
the enum is `INVALID_ARGUMENT`. It completes once the press is sent, with no volume level or screen state, so assert on
what the screen shows next.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `button` | [HardwareButton](/api/E2E.Mobile/HardwareButton/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

**Exceptions**

| Type | Condition |
| --- | --- |
| [TestException](/api/E2E/TestException/) | `INVALID_ARGUMENT`: a value that is not one of the three buttons. Nothing is sent to the device. |

<a id="E2E_Mobile_MobileContext_PressRemoteAsync_"></a>
<a id="E2E_Mobile_MobileContext_PressRemoteAsync_E2E_Mobile_RemoteKey_System_Threading_CancellationToken_"></a>

### PressRemoteAsync(RemoteKey, CancellationToken)


```csharp
public Task PressRemoteAsync(RemoteKey key, CancellationToken cancellationToken = default)
```


Presses one TV remote button: the D-pad's [Up](/api/E2E.Mobile/RemoteKey/#E2E_Mobile_RemoteKey_Up), [Down](/api/E2E.Mobile/RemoteKey/#E2E_Mobile_RemoteKey_Down), [Left](/api/E2E.Mobile/RemoteKey/#E2E_Mobile_RemoteKey_Left)
and [Right](/api/E2E.Mobile/RemoteKey/#E2E_Mobile_RemoteKey_Right), [Select](/api/E2E.Mobile/RemoteKey/#E2E_Mobile_RemoteKey_Select) to activate what is focused, [Back](/api/E2E.Mobile/RemoteKey/#E2E_Mobile_RemoteKey_Back),
[Menu](/api/E2E.Mobile/RemoteKey/#E2E_Mobile_RemoteKey_Menu) and [Home](/api/E2E.Mobile/RemoteKey/#E2E_Mobile_RemoteKey_Home), and the media keys. On an Apple TV, [Back](/api/E2E.Mobile/RemoteKey/#E2E_Mobile_RemoteKey_Back)
and [Menu](/api/E2E.Mobile/RemoteKey/#E2E_Mobile_RemoteKey_Menu) press the same Siri Remote button; any other button or device is
`UNSUPPORTED_CAPABILITY`: agent-device serves a remote on Android TV and tvOS targets only, and an Apple TV has no media
buttons. A value outside the enum is `INVALID_ARGUMENT`. It completes once the press is sent, so assert on what the
screen shows next.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `key` | [RemoteKey](/api/E2E.Mobile/RemoteKey/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

**Exceptions**

| Type | Condition |
| --- | --- |
| [TestException](/api/E2E/TestException/) | `INVALID_ARGUMENT`: a value that is not one of the remote keys. Nothing is sent to the device. |

<a id="E2E_Mobile_MobileContext_SetAirplaneModeAsync_"></a>
<a id="E2E_Mobile_MobileContext_SetAirplaneModeAsync_System_Boolean_System_Threading_CancellationToken_"></a>

### SetAirplaneModeAsync(bool, CancellationToken)


```csharp
public Task SetAirplaneModeAsync(bool enabled, CancellationToken cancellationToken = default)
```


Switches an Android device's airplane mode, Wi-Fi and cellular together; Android 11 or newer. On iOS, as for
`SetNetworkAsync`, `true` is `UNSUPPORTED_CAPABILITY` and `false` sends nothing.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `enabled` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Mobile_MobileContext_SetAppearanceAsync_"></a>
<a id="E2E_Mobile_MobileContext_SetAppearanceAsync_E2E_Mobile_Appearance_System_Threading_CancellationToken_"></a>

### SetAppearanceAsync(Appearance, CancellationToken)


```csharp
public Task SetAppearanceAsync(Appearance appearance, CancellationToken cancellationToken = default)
```


Sets the system appearance.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `appearance` | [Appearance](/api/E2E.Mobile/Appearance/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Mobile_MobileContext_SetBiometricsAsync_"></a>
<a id="E2E_Mobile_MobileContext_SetBiometricsAsync_E2E_Mobile_BiometricSensor_E2E_Mobile_BiometricResult_System_Threading_CancellationToken_"></a>

### SetBiometricsAsync(BiometricSensor, BiometricResult, CancellationToken)


```csharp
public Task SetBiometricsAsync(BiometricSensor sensor, BiometricResult result, CancellationToken cancellationToken = default)
```


Simulates one biometric attempt on the open app. `faceid` and `touchid` work on an iOS simulator;
`fingerprint` works on an Android emulator and on a phone that exposes `cmd fingerprint`. Any other
pair is `UNSUPPORTED_CAPABILITY`. An Android app's prompt reads the touch only once the device has a
screen lock and an enrolled fingerprint, which `EnrollBiometricsAsync` cannot set up.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `sensor` | [BiometricSensor](/api/E2E.Mobile/BiometricSensor/) |  |
| `result` | [BiometricResult](/api/E2E.Mobile/BiometricResult/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Mobile_MobileContext_SetClipboardAsync_"></a>
<a id="E2E_Mobile_MobileContext_SetClipboardAsync_System_String_System_Threading_CancellationToken_"></a>

### SetClipboardAsync(string, CancellationToken)


```csharp
public Task SetClipboardAsync(string text, CancellationToken cancellationToken = default)
```


Writes the clipboard. Fails with `UNSUPPORTED_CAPABILITY` on an Android build with no shell command for the
clipboard service (the Android 16 emulator is one).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `text` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Mobile_MobileContext_SetLocaleAsync_"></a>
<a id="E2E_Mobile_MobileContext_SetLocaleAsync_System_String_System_Threading_CancellationToken_"></a>

### SetLocaleAsync(string, CancellationToken)


```csharp
public Task SetLocaleAsync(string locale, CancellationToken cancellationToken = default)
```


Sets the device's language and region from a BCP 47 tag of a language, an optional script, and an optional region
(`"fr-FR"`, `"ja"`, `"zh-Hans-CN"`); any other value is `INVALID_ARGUMENT` before any device command. It changes
the whole device, every app on it: an iOS simulator's `AppleLanguages` and `AppleLocale`, an Android 8.0 or newer
device's system locale list. An iOS app reads its locale at launch, so call it before `App.OpenAsync()`, or relaunch; Android
applies it to running apps at once. When the attempt ends (a serial group's whole attempt), the engine puts back the locale the
device had before its first `SetLocaleAsync`. A physical iPhone, and any device agent-device cannot change the locale of, is
`UNSUPPORTED_CAPABILITY`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `locale` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Mobile_MobileContext_SetLocationAsync_"></a>
<a id="E2E_Mobile_MobileContext_SetLocationAsync_E2E_Mobile_Coordinates_System_Threading_CancellationToken_"></a>

### SetLocationAsync(Coordinates, CancellationToken)


```csharp
public Task SetLocationAsync(Coordinates coordinates, CancellationToken cancellationToken = default)
```


Sets the simulated location, switching location services on first on Android. A latitude outside -90 to 90, a
longitude outside -180 to 180, or either one not a finite number is `INVALID_ARGUMENT`, before any device
command.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `coordinates` | [Coordinates](/api/E2E.Mobile/Coordinates/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Mobile_MobileContext_SetNetworkAsync_"></a>
<a id="E2E_Mobile_MobileContext_SetNetworkAsync_E2E_Mobile_NetworkState_System_Threading_CancellationToken_"></a>

### SetNetworkAsync(NetworkState, CancellationToken)


```csharp
public Task SetNetworkAsync(NetworkState state, CancellationToken cancellationToken = default)
```


Switches an Android device's Wi-Fi. Cellular data stays on, so an emulator hands the app over to its cellular
link; `SetAirplaneModeAsync` with `true` cuts both. On iOS [Offline](/api/E2E.Mobile/NetworkState/#E2E_Mobile_NetworkState_Offline) is
`UNSUPPORTED_CAPABILITY`, since a simulator shares the Mac's network and simctl can only repaint its status
bar; [Online](/api/E2E.Mobile/NetworkState/#E2E_Mobile_NetworkState_Online) sends nothing there, so a cleanup hook shared with Android passes.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `state` | [NetworkState](/api/E2E.Mobile/NetworkState/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Mobile_MobileContext_SetOrientationAsync_"></a>
<a id="E2E_Mobile_MobileContext_SetOrientationAsync_E2E_Mobile_DeviceOrientation_System_Threading_CancellationToken_"></a>

### SetOrientationAsync(DeviceOrientation, CancellationToken)


```csharp
public Task SetOrientationAsync(DeviceOrientation orientation, CancellationToken cancellationToken = default)
```


Rotates the device.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `orientation` | [DeviceOrientation](/api/E2E.Mobile/DeviceOrientation/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Mobile_MobileContext_SetPermissionAsync_"></a>
<a id="E2E_Mobile_MobileContext_SetPermissionAsync_E2E_Mobile_DevicePermission_E2E_Mobile_PermissionState_System_Threading_CancellationToken_"></a>

### SetPermissionAsync(DevicePermission, PermissionState, CancellationToken)


```csharp
public Task SetPermissionAsync(DevicePermission permission, PermissionState state, CancellationToken cancellationToken = default)
```


Grants, denies, or resets one permission for the pinned app, which need not be running. A change terminates a
running app on iOS, a revoke one on Android, so it goes before the `app.open()` a test starts with.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `permission` | [DevicePermission](/api/E2E.Mobile/DevicePermission/) |  |
| `state` | [PermissionState](/api/E2E.Mobile/PermissionState/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Mobile_MobileContext_SetPermissionAsync_System_String_System_String_System_Threading_CancellationToken_"></a>

### SetPermissionAsync(string?, string?, CancellationToken)


```csharp
public Task SetPermissionAsync(string? permission, string? state, CancellationToken cancellationToken = default)
```


The name form of `SetPermissionAsync`, for a name read from
outside the code. A name or state agent-device does not set is refused before any device command, a misspelled name with the
name it means (`"camra"` names `"camera"`), and a `null` name or state as `undefined`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `permission` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `state` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

**Exceptions**

| Type | Condition |
| --- | --- |
| [TestException](/api/E2E/TestException/) | `INVALID_ARGUMENT`: a name or state that is not one of the wire names. |

The step records the name only when it is one agent-device sets; any other text is recorded as `unknown`. The refusal
messages echo the name as given, as upstream's do.

<a id="E2E_Mobile_MobileContext_ShakeAsync_"></a>
<a id="E2E_Mobile_MobileContext_ShakeAsync_System_Threading_CancellationToken_"></a>

### ShakeAsync(CancellationToken)


```csharp
public Task ShakeAsync(CancellationToken cancellationToken = default)
```


Shakes the device once: the simulator's shake gesture on an iPhone or iPad simulator, the emulator console's accelerometer
shake on an Android emulator. A physical device, a TV or watch target, and a device a provider drives through its own
backend are `UNSUPPORTED_CAPABILITY`. It completes once the shake is sent, so assert on what the app shows next: a
React Native dev build opens its dev menu, and an app with a shake handler runs it.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Mobile_MobileContext_UnlockAsync_"></a>
<a id="E2E_Mobile_MobileContext_UnlockAsync_System_Threading_CancellationToken_"></a>

### UnlockAsync(CancellationToken)


```csharp
public Task UnlockAsync(CancellationToken cancellationToken = default)
```


Unlocks the screen and completes once the device reports it unlocked. Nothing brings an app to the front: check the
screen you expect next. Android wakes the screen and dismisses the keyguard, an iOS simulator swipes up from the
bottom edge. A display that is off turns on even when the screen is not locked (Android always sends its wake key);
an unlocked screen that is on stays as it is. The exception is an iPhone simulator with an always-on display, such
as the iPhone 17 Pro: the unlock can leave its display off, and on iOS 26.5 the text a later fill types does not
reach the app. It never enters a PIN, pattern, password, or passcode: a lock that asks for one is
`UNSUPPORTED_CAPABILITY`, and so is a device agent-device cannot lock (a physical iPhone or iPad, a TV, a
device a provider drives through a backend that has no lock command).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)
