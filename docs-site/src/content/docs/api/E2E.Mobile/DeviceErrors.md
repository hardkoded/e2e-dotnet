---
title: "DeviceErrors"
description: "Translation of agent-device failures onto the engine error contract. <table><thead><tr><th class=\"term\">agent-device failure</th><th class=\"description\">Code..."
editUrl: false
prev: false
next: false
sidebar:
  label: "DeviceErrors"
  hidden: true
---

<a id="E2E_Mobile_DeviceErrors"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public static class DeviceErrors
```


Translation of agent-device failures onto the engine error contract.

&lt;table&gt;&lt;thead&gt;&lt;tr&gt;&lt;th class="term"&gt;agent-device failure&lt;/th&gt;&lt;th class="description"&gt;Code&lt;/th&gt;&lt;/tr&gt;&lt;/thead&gt;&lt;tbody&gt;&lt;tr&gt;&lt;td class="term"&gt;already an engine, test, or configuration error&lt;/td&gt;&lt;td class="description"&gt;passed through untouched&lt;/td&gt;&lt;/tr&gt;&lt;tr&gt;&lt;td class="term"&gt;cancellation&lt;/td&gt;&lt;td class="description"&gt;CANCELLED&lt;/td&gt;&lt;/tr&gt;&lt;tr&gt;&lt;td class="term"&gt;SESSION_NOT_FOUND, or a session-or-device-selector refusal&lt;/td&gt;&lt;td class="description"&gt;INVALID_STATE&lt;/td&gt;&lt;/tr&gt;&lt;tr&gt;&lt;td class="term"&gt;UNSUPPORTED_OPERATION, NOT_IMPLEMENTED, UNSUPPORTED_PLATFORM, or "not supported on this device" under any code&lt;/td&gt;&lt;td class="description"&gt;UNSUPPORTED_CAPABILITY&lt;/td&gt;&lt;/tr&gt;&lt;tr&gt;&lt;td class="term"&gt;a daemon with no runtime for the command (`details.reason`)&lt;/td&gt;&lt;td class="description"&gt;UNSUPPORTED_CAPABILITY&lt;/td&gt;&lt;/tr&gt;&lt;tr&gt;&lt;td class="term"&gt;a stale-ref refusal, by `details.reason` (action paths only)&lt;/td&gt;&lt;td class="description"&gt;NODE_STALE (retryable)&lt;/td&gt;&lt;/tr&gt;&lt;tr&gt;&lt;td class="term"&gt;`target_still_moving` with `details.dispatched: no`&lt;/td&gt;&lt;td class="description"&gt;NODE_STALE (retryable)&lt;/td&gt;&lt;/tr&gt;&lt;tr&gt;&lt;td class="term"&gt;a covered or keyboard-occluded target, `dispatched: no`&lt;/td&gt;&lt;td class="description"&gt;NOT_ACTIONABLE, with the hint&lt;/td&gt;&lt;/tr&gt;&lt;tr&gt;&lt;td class="term"&gt;a target with no screen origin to aim at, `dispatched: no`&lt;/td&gt;&lt;td class="description"&gt;NOT_ACTIONABLE, with the hint&lt;/td&gt;&lt;/tr&gt;&lt;tr&gt;&lt;td class="term"&gt;the iOS runner busy, wedged, or past its watchdog; a snapshot the runner acquired but could not present&lt;/td&gt;&lt;td class="description"&gt;ENGINE_FAILURE, naming the runner and the recovery&lt;/td&gt;&lt;/tr&gt;&lt;tr&gt;&lt;td class="term"&gt;APP_NOT_INSTALLED on an open, clear-state, or app-targeted permission&lt;/td&gt;&lt;td class="description"&gt;TEST_SETUP_FAILED, naming the app&lt;/td&gt;&lt;/tr&gt;&lt;tr&gt;&lt;td class="term"&gt;anything else, agent-device's own timeouts included&lt;/td&gt;&lt;td class="description"&gt;ENGINE_FAILURE with the text&lt;/td&gt;&lt;/tr&gt;&lt;/tbody&gt;&lt;/table&gt;
`OPERATION_TIMEOUT` is never produced here. In the contract it means the harness budget expired,
which `RunCommandAsync<T>` already reports as cancelled, and core replaces its message with
a bare `operation timed out`. A timeout agent-device itself reports (a simulator boot, the runner
connecting, an app launch) is a device-side fault whose text is the diagnosis, so it stays
`ENGINE_FAILURE` and keeps its message and hint.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/DeviceErrors.cs)

## Fields

<a id="E2E_Mobile_DeviceErrors_DpUnsupportedReason"></a>

### DpUnsupportedReason


```csharp
public const string DpUnsupportedReason = "dp_coordinates_unsupported"
```


Why the agent-device client refused a command in density-independent pixels without sending it: the daemon is older than 0.21.47
and does not convert. It refuses every command the same way, a close included, so the daemon never opens a session. Upstream's
`DP_UNSUPPORTED_REASON`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

## Methods

<a id="E2E_Mobile_DeviceErrors_AppNotInstalled_"></a>
<a id="E2E_Mobile_DeviceErrors_AppNotInstalled_System_Exception_System_String_System_String_System_String_"></a>

### AppNotInstalled(Exception, string, string?, string)


```csharp
public static Exception AppNotInstalled(Exception error, string app, string? where, string operation = "open")
```


Reports a missing app as a setup failure with e2e install instructions.
Keeps the original cause and passes other failures through unchanged.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `error` | [Exception](https://learn.microsoft.com/dotnet/api/system.exception) |  |
| `app` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `where` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `operation` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [Exception](https://learn.microsoft.com/dotnet/api/system.exception)

<a id="E2E_Mobile_DeviceErrors_DaemonRequestSent_"></a>
<a id="E2E_Mobile_DeviceErrors_DaemonRequestSent_System_Exception_"></a>

### DaemonRequestSent(Exception?)


```csharp
public static bool? DaemonRequestSent(Exception? error)
```


Whether a translated command reached the agent-device daemon, as the client's transport reports it: `false` when the
request never left this process, `true` when it was sent and no usable answer came back, so the command may still take
effect. Sent is `details.daemonRequestSent: true`, a reply the transport could not read or parse, or
`details.dispatched: 'unknown'`. Null for any other failure, the daemon's own answer included. `dispatched: 'no'`
proves nothing here: the client stamps it on a sent `record`, a command that does not act on the app. Upstream's
`daemonRequestSent`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `error` | [Exception](https://learn.microsoft.com/dotnet/api/system.exception) |  |

**Returns:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Mobile_DeviceErrors_DensityUnknown_"></a>
<a id="E2E_Mobile_DeviceErrors_DensityUnknown_System_String_System_Exception_"></a>

### DensityUnknown(string, Exception?)


```csharp
public static EngineException DensityUnknown(string operation, Exception? cause = null)
```


Fails `operation` on an Android device that reports no display density to convert its coordinates to
density-independent pixels (dp) with, naming `Coordinates = Px`. Upstream's `densityUnknown`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `operation` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `cause` | [Exception](https://learn.microsoft.com/dotnet/api/system.exception) |  |

**Returns:** [EngineException](/api/E2E/EngineException/)

<a id="E2E_Mobile_DeviceErrors_IsAppNotInstalled_"></a>
<a id="E2E_Mobile_DeviceErrors_IsAppNotInstalled_System_Exception_"></a>

### IsAppNotInstalled(Exception?)


```csharp
public static bool IsAppNotInstalled(Exception? error)
```


True for a translated failure agent-device refused as `APP_NOT_INSTALLED` (an `open`, or the `settings.update` of a
permission or clear-state wrap), or the `TEST_SETUP_FAILED` that `AppNotInstalled` builds from one (it keeps that error as its inner exception).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `error` | [Exception](https://learn.microsoft.com/dotnet/api/system.exception) |  |

**Returns:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Mobile_DeviceErrors_IsAppNotRunning_"></a>
<a id="E2E_Mobile_DeviceErrors_IsAppNotRunning_System_Exception_"></a>

### IsAppNotRunning(Exception?)


```csharp
public static bool IsAppNotRunning(Exception? error)
```


True for a translated read the iOS runner refused because XCTest sees the app as not running. A physical device
answers `devicectl` launch before that state catches up, so this follows an `open` or `restart` for a
moment; any other time the app has exited.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `error` | [Exception](https://learn.microsoft.com/dotnet/api/system.exception) |  |

**Returns:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Mobile_DeviceErrors_IsDensityUnknown_"></a>
<a id="E2E_Mobile_DeviceErrors_IsDensityUnknown_System_Exception_"></a>

### IsDensityUnknown(Exception?)


```csharp
public static bool IsDensityUnknown(Exception? error)
```


Whether `error` is the refusal `DensityUnknown` builds. Upstream's `isDensityUnknown`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `error` | [Exception](https://learn.microsoft.com/dotnet/api/system.exception) |  |

**Returns:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Mobile_DeviceErrors_IsDpUnsupported_"></a>
<a id="E2E_Mobile_DeviceErrors_IsDpUnsupported_System_Exception_"></a>

### IsDpUnsupported(Exception?)


```csharp
public static bool IsDpUnsupported(Exception? cause)
```


Whether the agent-device client refused a command, unsent, because the daemon does not convert Android coordinates to dp. Upstream's `isDpUnsupported`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cause` | [Exception](https://learn.microsoft.com/dotnet/api/system.exception) |  |

**Returns:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Mobile_DeviceErrors_IsIncompleteAndroidCapture_"></a>
<a id="E2E_Mobile_DeviceErrors_IsIncompleteAndroidCapture_System_Exception_"></a>

### IsIncompleteAndroidCapture(Exception?)


```csharp
public static bool IsIncompleteAndroidCapture(Exception? error)
```


True for a translated failure of the Android helper before it captured a hierarchy at startup. Only launch readiness may
retry this: reading it as an empty screen in a locator could let an assertion about a missing element pass. Upstream's
`isIncompleteAndroidCapture`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `error` | [Exception](https://learn.microsoft.com/dotnet/api/system.exception) |  |

**Returns:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Mobile_DeviceErrors_IsNoActiveRecording_"></a>
<a id="E2E_Mobile_DeviceErrors_IsNoActiveRecording_System_Exception_"></a>

### IsNoActiveRecording(Exception?)


```csharp
public static bool IsNoActiveRecording(Exception? error)
```


True for a translated `record` stop the agent-device daemon refused because it holds no recording for the session:
`INVALID_ARGS` with the message `no active recording` (0.22.0), which carries no `details.reason` to read
instead. Upstream's `isNoActiveRecording`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `error` | [Exception](https://learn.microsoft.com/dotnet/api/system.exception) |  |

**Returns:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Mobile_DeviceErrors_IsNoSession_"></a>
<a id="E2E_Mobile_DeviceErrors_IsNoSession_System_Exception_"></a>

### IsNoSession(Exception)


```csharp
public static bool IsNoSession(Exception cause)
```


Whether agent-device refused a command because its session does not exist: closed already, or never opened. Upstream's `isNoSession`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cause` | [Exception](https://learn.microsoft.com/dotnet/api/system.exception) |  |

**Returns:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Mobile_DeviceErrors_IsRunnerFailure_"></a>
<a id="E2E_Mobile_DeviceErrors_IsRunnerFailure_System_Exception_"></a>

### IsRunnerFailure(Exception?)


```csharp
public static bool IsRunnerFailure(Exception? error)
```


True for a translated failure of the iOS automation runner itself: busy, wedged, or past its
watchdog. The runner, not the app, is what needs attention, so a caller that tolerates a runner that
did not start (warm-up) must not tolerate this.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `error` | [Exception](https://learn.microsoft.com/dotnet/api/system.exception) |  |

**Returns:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Mobile_DeviceErrors_IsSessionAlreadyActive_"></a>
<a id="E2E_Mobile_DeviceErrors_IsSessionAlreadyActive_System_Exception_"></a>

### IsSessionAlreadyActive(Exception)


```csharp
public static bool IsSessionAlreadyActive(Exception cause)
```


Whether agent-device refused a device-only `apps.open` because the named session is already active (for example, a concurrent open won the race). Upstream's `isSessionAlreadyActive`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cause` | [Exception](https://learn.microsoft.com/dotnet/api/system.exception) |  |

**Returns:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Mobile_DeviceErrors_IsSnapshotPresentationFailure_"></a>
<a id="E2E_Mobile_DeviceErrors_IsSnapshotPresentationFailure_System_Exception_"></a>

### IsSnapshotPresentationFailure(Exception?)


```csharp
public static bool IsSnapshotPresentationFailure(Exception? error)
```


True for a translated snapshot the iOS runner acquired but could not present. The check is per
capture and the capture is a read, so one retry is safe and usually enough.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `error` | [Exception](https://learn.microsoft.com/dotnet/api/system.exception) |  |

**Returns:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Mobile_DeviceErrors_IsUnreadableCapture_"></a>
<a id="E2E_Mobile_DeviceErrors_IsUnreadableCapture_System_Exception_"></a>

### IsUnreadableCapture(Exception?)


```csharp
public static bool IsUnreadableCapture(Exception? error)
```


True for a translated snapshot agent-device took on Android but found too little foreground content in to read. The
screen is still arriving, so a caller that polls may read it as nothing there yet.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `error` | [Exception](https://learn.microsoft.com/dotnet/api/system.exception) |  |

**Returns:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Mobile_DeviceErrors_Message_"></a>
<a id="E2E_Mobile_DeviceErrors_Message_System_Exception_"></a>

### Message(Exception)


```csharp
public static string Message(Exception cause)
```


A failure's message in agent-device's normalized form.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cause` | [Exception](https://learn.microsoft.com/dotnet/api/system.exception) |  |

**Returns:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_DeviceErrors_RefusedSwipePathAsync_"></a>
<a id="E2E_Mobile_DeviceErrors_RefusedSwipePathAsync_System_Exception_System_String_System_Boolean_E2E_Engine_OperationOrigin_System_Func_System_Threading_Tasks_Task_E2E_Mobile_ViewportSize___"></a>

### `RefusedSwipePathAsync(Exception, string, bool, OperationOrigin, Func<Task<ViewportSize>>)`


```csharp
public static Task<Exception> RefusedSwipePathAsync(Exception cause, string operation, bool timed, OperationOrigin origin, Func<Task<ViewportSize>> screen)
```


A `screen.swipe({ from, to })` agent-device refused for a path outside its viewport: `NOT_ACTIONABLE`, since nothing was
sent and the device is fine. The keyboard hint shows only when the keyboard is what refused it. A test is told to pass
`duration`; the agent, whose swipe takes none, is told to dismiss the keyboard or end the swipe above it. The keyboard refused
it for an untimed swipe whose refused point lies inside the screen (`screen`, read fresh, with agent-device's
1-point inset) but below the viewport's cut bottom edge, the only point a timed pan would take. Any other refusal keeps
agent-device's own hint (an edge point, screenshot pixels), and an error with another reason is returned unchanged.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cause` | [Exception](https://learn.microsoft.com/dotnet/api/system.exception) |  |
| `operation` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `timed` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) |  |
| `origin` | [OperationOrigin](/api/E2E.Engine/OperationOrigin/) |  |
| `screen` | [Func&lt;Task&lt;ViewportSize&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-1) |  |

**Returns:** [Task&lt;Exception&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Mobile_DeviceErrors_RunCommandAsync_"></a>
<a id="E2E_Mobile_DeviceErrors_RunCommandAsync__1_System_String_System_Func_System_Threading_CancellationToken_System_Threading_Tasks_Task___0___System_Threading_CancellationToken_System_String_System_Threading_CancellationToken_System_Func_System_Boolean__"></a>

### `RunCommandAsync<T>(string, Func<CancellationToken, Task<T>>, CancellationToken, string?, CancellationToken, Func<bool>?)`


```csharp
public static Task<T> RunCommandAsync<T>(string label, Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken, string? where = null, CancellationToken timeoutSignal = default, Func<bool>? inputSent = null)
```


Runs one agent-device command under a cancellation token and translates its failure onto the engine
taxonomy: the one boundary every command crosses.

**Type parameters**

| Name | Description |
| --- | --- |
| `T` |  |

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `label` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `work` | [Func&lt;CancellationToken, Task&lt;T&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-2) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |
| `where` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `timeoutSignal` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |
| `inputSent` | [Func&lt;bool&gt;](https://learn.microsoft.com/dotnet/api/system.func-1) |  |

**Returns:** [Task&lt;T&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Mobile_DeviceErrors_StaleOr_"></a>
<a id="E2E_Mobile_DeviceErrors_StaleOr_System_Exception_System_String_System_String_"></a>

### StaleOr(Exception, string, string?)


```csharp
public static Exception StaleOr(Exception cause, string operation, string? where = null)
```


Like `TranslateError`, but a ref agent-device refused as stale becomes retryable
`NODE_STALE`: nothing was dispatched, so the harness may re-observe and re-resolve the node
instead of failing the action. Existing stale-ref reasons are sufficient on their own: Android dialog
recovery can mark a refused drag as `dispatched: unknown`. A `target_still_moving` refusal
additionally requires `dispatched: no`; missing or unknown dispatch is not retryable.
A target agent-device refused for a reason in `NotActionableReasons` with nothing dispatched is
`NOT_ACTIONABLE`, with the move that gets past it: an action failure on a healthy device, never an infrastructure one.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cause` | [Exception](https://learn.microsoft.com/dotnet/api/system.exception) |  |
| `operation` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `where` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [Exception](https://learn.microsoft.com/dotnet/api/system.exception)

<a id="E2E_Mobile_DeviceErrors_TranslateError_"></a>
<a id="E2E_Mobile_DeviceErrors_TranslateError_System_Exception_System_String_System_String_"></a>

### TranslateError(Exception, string, string?)


```csharp
public static Exception TranslateError(Exception cause, string operation, string? where = null)
```


Translates an unexpected agent-device error at the contract boundary. `where` names
the session and device the command ran under, for the messages whose recovery is per device.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cause` | [Exception](https://learn.microsoft.com/dotnet/api/system.exception) |  |
| `operation` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `where` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [Exception](https://learn.microsoft.com/dotnet/api/system.exception)
