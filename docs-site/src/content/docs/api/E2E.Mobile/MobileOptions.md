---
title: "MobileOptions"
description: "Options of the device engine: which devices it drives and how. At most one of Device, Devices, and Provider is set."
editUrl: false
prev: false
next: false
sidebar:
  label: "MobileOptions"
  hidden: true
---

<a id="E2E_Mobile_MobileOptions"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public sealed record MobileOptions : IEquatable<MobileOptions>
```


Options of the device engine: which devices it drives and how. At most one of [Device](#E2E_Mobile_MobileOptions_Device),
[Devices](#E2E_Mobile_MobileOptions_Devices), and [Provider](#E2E_Mobile_MobileOptions_Provider) is set.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;MobileOptions&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/MobileOptions.cs)

## Fields

<a id="E2E_Mobile_MobileOptions_DefaultSettleMilliseconds"></a>

### DefaultSettleMilliseconds


```csharp
public const int DefaultSettleMilliseconds = 150
```


**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Mobile_MobileOptions_DefaultTransitionMilliseconds"></a>

### DefaultTransitionMilliseconds


```csharp
public const int DefaultTransitionMilliseconds = 500
```


**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

## Properties

<a id="E2E_Mobile_MobileOptions_App_"></a>
<a id="E2E_Mobile_MobileOptions_App"></a>

### App


```csharp
public MobileAppDeclaration App { get; init; }
```


The app under test.

**Value:** [MobileAppDeclaration](/api/E2E.Mobile/MobileAppDeclaration/)

<a id="E2E_Mobile_MobileOptions_Coordinates_"></a>
<a id="E2E_Mobile_MobileOptions_Coordinates"></a>

### Coordinates


```csharp
public MobileCoordinates? Coordinates { get; init; }
```


The unit of element boxes, the viewport, and points on Android. [Dp](/api/E2E.Mobile/MobileCoordinates/#E2E_Mobile_MobileCoordinates_Dp) (the default when null) uses
density-independent pixels, like points on iOS. [Px](/api/E2E.Mobile/MobileCoordinates/#E2E_Mobile_MobileCoordinates_Px) keeps the screen's physical pixels, for a device that reports no
display density, an agent-device daemon older than 0.21.47, or a suite written in physical pixels. Android only: iOS always uses points,
and an iOS target that sets it fails with `INVALID_CONFIG`.

**Value:** `MobileCoordinates?`

<a id="E2E_Mobile_MobileOptions_Device_"></a>
<a id="E2E_Mobile_MobileOptions_Device"></a>

### Device


```csharp
public string? Device { get; init; }
```


Device to use: a simulator or emulator by name, simulator UDID, or emulator serial (`emulator-5554`),
or a connected phone by name or by the id `agent-device devices --platform <platform>` lists it under: its UDID on iOS, its adb serial on Android. Use the id to tell two phones of the same model apart. Omit all three device options to use every booted device of the platform that no other agent-device session holds. A paired iPhone or iPad that is reachable (USB or network) counts as booted and joins the pool. With none booted, agent-device boots a shut-down one (on iOS an iPhone over an iPad over an Apple TV, on Android a phone or tablet over a TV, then the newest OS, then name order), and with every booted one held, prepare fails.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_MobileOptions_Devices_"></a>
<a id="E2E_Mobile_MobileOptions_Devices"></a>

### Devices


```csharp
public IReadOnlyList<string>? Devices { get; init; }
```


A pool of devices: the engine declares one worker per entry, and worker slot `n` drives the
`n`th.

**Value:** [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Mobile_MobileOptions_Platform_"></a>
<a id="E2E_Mobile_MobileOptions_Platform"></a>

### Platform


```csharp
public required MobilePlatform Platform { get; init; }
```


Platform the target's device runs.

**Value:** [MobilePlatform](/api/E2E.Mobile/MobilePlatform/)

<a id="E2E_Mobile_MobileOptions_Provider_"></a>
<a id="E2E_Mobile_MobileOptions_Provider"></a>

### Provider


```csharp
public IDeviceProvider? Provider { get; init; }
```


A provider leases hosted devices instead: one per worker slot at prepare, all released when the run ends.

**Value:** [IDeviceProvider](/api/E2E.Mobile/IDeviceProvider/)

<a id="E2E_Mobile_MobileOptions_Session_"></a>
<a id="E2E_Mobile_MobileOptions_Session"></a>

### Session


```csharp
public string? Session { get; init; }
```


agent-device session name prefix: worker `n` drives its device under
`<session>-h<host>-p<pid>-<run id>-t<target hash>-<n>` (`e2e-` by default), and a second context
beside it under the worker's session with `-ctx-<id>` added, owned by the worker's own pid. Every run and nested
`Launch.LaunchAsync` has its own run id, and a later run on the same machine closes sessions left by a killed pid. When an
agent-device session of exactly this name or address is already open, the target attaches to it instead: one worker on its device,
nothing booted, and the session left open. `AGENT_DEVICE_SESSION` in the environment attaches to the session it names, and
fails when it is not open. `app.close()` is refused on an attached session. Neither applies to a [IDeviceProvider](/api/E2E.Mobile/IDeviceProvider/).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_MobileOptions_Settle_"></a>
<a id="E2E_Mobile_MobileOptions_Settle"></a>

### Settle


```csharp
public bool Settle { get; init; }
```


False skips the settle wait (upstream's `settle: false`); [SettleMilliseconds](#E2E_Mobile_MobileOptions_SettleMilliseconds) is then not used.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Mobile_MobileOptions_SettleMilliseconds_"></a>
<a id="E2E_Mobile_MobileOptions_SettleMilliseconds"></a>

### SettleMilliseconds


```csharp
public int SettleMilliseconds { get; init; }
```


How long the UI must hold still after a tap, fill, screen scroll, or back before the agent observes
again, in milliseconds; [Settle](#E2E_Mobile_MobileOptions_Settle) false skips the wait. The wait keeps that observation
off a transition frame; the runner's own polling (`Expect`, actions waiting for their node) covers
the rest, so a short window suffices. Default 150. Every frame of a running animation changes the tree, so a
150 ms window still catches a transition in flight; raise it for slow devices or apps that settle in stages, or
lower it to 0 to keep only the first re-observation. A negative value is `INVALID_CONFIG`. The agent's
actions and `Device.BackAsync` carry the wait; a test's steps do not settle, and `Expect` verifies their outcome; they rely on [TransitionMilliseconds](#E2E_Mobile_MobileOptions_TransitionMilliseconds) and polling.

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Mobile_MobileOptions_Snapshot_"></a>
<a id="E2E_Mobile_MobileOptions_Snapshot"></a>

### Snapshot


```csharp
public SnapshotMode Snapshot { get; init; }
```


**Value:** [SnapshotMode](/api/E2E.Mobile/SnapshotMode/)

<a id="E2E_Mobile_MobileOptions_TargetName_"></a>
<a id="E2E_Mobile_MobileOptions_TargetName"></a>

### TargetName


```csharp
public string TargetName { get; init; }
```


The name of the target the engine serves, which names its sessions and its pool variable.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_MobileOptions_TransitionMilliseconds_"></a>
<a id="E2E_Mobile_MobileOptions_TransitionMilliseconds"></a>

### TransitionMilliseconds


```csharp
public int TransitionMilliseconds { get; init; }
```


How long a control that appeared or moved with the last action is given to finish arriving before a test
acts on it, in milliseconds. Default 500, the length of a modal or screen transition. If the control changes during the
wait, the action fails with a retryable `NODE_STALE` and a locator resolves it again. Unmoved controls are acted
on immediately only when keyboard visibility is unchanged. Opening or closing the keyboard also uses the remaining
budget. A test's screen swipe waits out the remaining budget. Within one `Screen.ScrollUntilVisibleAsync` call, only the first
swipe uses the full budget: repeat swipes cap it at 500 ms. Actions at a point chosen blind, with no read since the last action, wait out
the remaining budget first in tests. Raise it for slower transitions.

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Mobile_MobileOptions_VideoTouches_"></a>
<a id="E2E_Mobile_MobileOptions_VideoTouches"></a>

### VideoTouches


```csharp
public bool VideoTouches { get; init; }
```


Whether a video the engine records through agent-device draws its touch indicator where a test tapped. Default false,
which records the plain screen and sends agent-device `hideTouches`. True adds a pass that draws the indicator
while the recording stops, for every attempt recorded this way, including one whose video `retain-on-failure` then
discards; that pass counts against the attempt's `CleanupTimeout` and can outlast it on a slow host. A device
provider's own recording ignores this option.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)
