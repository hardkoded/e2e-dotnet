---
title: "WindowsDriver"
description: "The Windows driver of the desktop engine: UI Automation, input, launch, and capture, called in process through P/Invoke and COM. Port of the Windows half of..."
editUrl: false
prev: false
next: false
sidebar:
  label: "WindowsDriver"
  hidden: true
---

<a id="E2E_Desktop_Win_WindowsDriver"></a>

Namespace: [E2E.Desktop.Win](/api/E2E.Desktop.Win/)


```csharp
public sealed class WindowsDriver : IDesktopDriver
```


The Windows driver of the desktop engine: UI Automation, input, launch, and capture, called in process through P/Invoke and
COM. Port of the Windows half of the `e2e-desktop-napi` crate (`lib.rs` and `win`), which upstream loads into
Node through NAPI-RS. Every call that talks to another process runs on a thread of its own, in COM's multithreaded apartment,
and answers an `Envelope<T>` (`{ ok, data }` or `{ ok, error }`), never an exception, so the engine maps
each failure onto its error contract. Constructing it on any other operating system throws
[PlatformNotSupportedException](https://learn.microsoft.com/dotnet/api/system.platformnotsupportedexception).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IDesktopDriver](/api/E2E.Desktop/IDesktopDriver/)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/Win/WindowsDriver.cs)

## Constructors

<a id="E2E_Desktop_Win_WindowsDriver__ctor_"></a>
<a id="E2E_Desktop_Win_WindowsDriver__ctor_System_String_"></a>

### WindowsDriver(string?)


```csharp
public WindowsDriver(string? version = null)
```


Creates the driver. `version` is the version of the package it ships in, which the loader reads; the assembly's version by default.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `version` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Exceptions**

| Type | Condition |
| --- | --- |
| [PlatformNotSupportedException](https://learn.microsoft.com/dotnet/api/system.platformnotsupportedexception) | This is not Windows on x64: the driver is built for nothing else. |

## Properties

<a id="E2E_Desktop_Win_WindowsDriver_Version_"></a>
<a id="E2E_Desktop_Win_WindowsDriver_Version"></a>

### Version


```csharp
public string Version { get; }
```


The version the driver came from.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

## Methods

<a id="E2E_Desktop_Win_WindowsDriver_ActAsync_"></a>
<a id="E2E_Desktop_Win_WindowsDriver_ActAsync_E2E_Desktop_ActRequest_"></a>

### ActAsync(ActRequest)


```csharp
public Task<Envelope<Nothing>> ActAsync(ActRequest request)
```


**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `request` | [ActRequest](/api/E2E.Desktop/ActRequest/) |  |

**Returns:** [Task&lt;Envelope&lt;Nothing&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Desktop_Win_WindowsDriver_CancelInput_"></a>
<a id="E2E_Desktop_Win_WindowsDriver_CancelInput_System_UInt32_"></a>

### CancelInput(uint)


```csharp
public void CancelInput(uint inputId)
```


Stops the action given `inputId`: it sends no input from then on.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `inputId` | [uint](https://learn.microsoft.com/dotnet/api/system.uint32) |  |

<a id="E2E_Desktop_Win_WindowsDriver_CheckComboAsync_"></a>
<a id="E2E_Desktop_Win_WindowsDriver_CheckComboAsync_System_String_"></a>

### CheckComboAsync(string)


```csharp
public Task<Envelope<Nothing>> CheckComboAsync(string combo)
```


Fails as [PressAsync(PressRequest)](/api/E2E.Desktop/IDesktopDriver/#E2E_Desktop_IDesktopDriver_PressAsync_E2E_Desktop_PressRequest_) would for a combo this Mac's keyboard layout cannot type, and sends nothing.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `combo` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [Task&lt;Envelope&lt;Nothing&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Desktop_Win_WindowsDriver_CloseWindowAsync_"></a>
<a id="E2E_Desktop_Win_WindowsDriver_CloseWindowAsync_System_Int32_System_String_System_Nullable_System_UInt32__System_Nullable_System_Int32__"></a>

### CloseWindowAsync(int, string, uint?, int?)


```csharp
public Task<Envelope<Nothing>> CloseWindowAsync(int pid, string windowId, uint? inputId = null, int? timeoutMs = null)
```


Closes a window as its close button does, and answers once it left the app's windows. `inputId` names the call, so [CancelInput(uint)](/api/E2E.Desktop/IDesktopDriver/#E2E_Desktop_IDesktopDriver_CancelInput_System_UInt32_) stops it before the button is pressed.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `pid` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |
| `windowId` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `inputId` | [uint?](https://learn.microsoft.com/dotnet/api/system.uint32) |  |
| `timeoutMs` | [int?](https://learn.microsoft.com/dotnet/api/system.int32) |  |

**Returns:** [Task&lt;Envelope&lt;Nothing&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

Closes a window as its close button does. `inputId` names it, so [CancelInput(uint)](#E2E_Desktop_Win_WindowsDriver_CancelInput_System_UInt32_) stops it before the button is pressed.

<a id="E2E_Desktop_Win_WindowsDriver_FocusWindowAsync_"></a>
<a id="E2E_Desktop_Win_WindowsDriver_FocusWindowAsync_System_Int32_System_String_System_Nullable_System_UInt32__System_Nullable_System_Int32__"></a>

### FocusWindowAsync(int, string, uint?, int?)


```csharp
public Task<Envelope<Nothing>> FocusWindowAsync(int pid, string windowId, uint? inputId = null, int? timeoutMs = null)
```


**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `pid` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |
| `windowId` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `inputId` | [uint?](https://learn.microsoft.com/dotnet/api/system.uint32) |  |
| `timeoutMs` | [int?](https://learn.microsoft.com/dotnet/api/system.int32) |  |

**Returns:** [Task&lt;Envelope&lt;Nothing&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

Brings a window and its app forward. `inputId` names it, so [CancelInput(uint)](#E2E_Desktop_Win_WindowsDriver_CancelInput_System_UInt32_) stops it before it changes the focus.

<a id="E2E_Desktop_Win_WindowsDriver_ForgetProcess_"></a>
<a id="E2E_Desktop_Win_WindowsDriver_ForgetProcess_System_Int32_"></a>

### ForgetProcess(int)


```csharp
public void ForgetProcess(int pid)
```


Drops the refs of a process that quit.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `pid` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |

<a id="E2E_Desktop_Win_WindowsDriver_InDock_"></a>
<a id="E2E_Desktop_Win_WindowsDriver_InDock_System_Int32_"></a>

### InDock(int)


```csharp
public bool? InDock(int pid)
```


Whether the app shows in the Dock; null when no app runs as `pid`. An app that does not, such as a menu bar app, may
run with no window at all. Upstream's `inDock`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `pid` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |

**Returns:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

Windows has no Dock, and no app there is read by anything but its windows: true while the process runs.

<a id="E2E_Desktop_Win_WindowsDriver_InputId_"></a>
<a id="E2E_Desktop_Win_WindowsDriver_InputId"></a>

### InputId()


```csharp
public uint InputId()
```


A fresh id for one call's input, unique across every worker thread of the process.

**Returns:** [uint](https://learn.microsoft.com/dotnet/api/system.uint32)

Unique across every worker of the process, which share the driver's cancel marks.

<a id="E2E_Desktop_Win_WindowsDriver_LaunchAsync_"></a>
<a id="E2E_Desktop_Win_WindowsDriver_LaunchAsync_E2E_Desktop_LaunchRequest_"></a>

### LaunchAsync(LaunchRequest)


```csharp
public Task<Envelope<Launched>> LaunchAsync(LaunchRequest request)
```


**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `request` | [LaunchRequest](/api/E2E.Desktop/LaunchRequest/) |  |

**Returns:** [Task&lt;Envelope&lt;Launched&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Desktop_Win_WindowsDriver_ListWindowsAsync_"></a>
<a id="E2E_Desktop_Win_WindowsDriver_ListWindowsAsync_System_Int32_"></a>

### ListWindowsAsync(int)


```csharp
public Task<Envelope<IReadOnlyList<RawWindow>>> ListWindowsAsync(int pid)
```


**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `pid` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |

**Returns:** [Task&lt;Envelope&lt;IReadOnlyList&lt;RawWindow&gt;&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Desktop_Win_WindowsDriver_MenuBarAsync_"></a>
<a id="E2E_Desktop_Win_WindowsDriver_MenuBarAsync_System_Int32_System_Int32_"></a>

### MenuBarAsync(int, int)


```csharp
public Task<Envelope<IReadOnlyList<RawMenuItem>>> MenuBarAsync(int pid, int timeoutMs)
```


Every item of an app's menu bar, with their submenus, read with the menus closed. Upstream's `menuBar`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `pid` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |
| `timeoutMs` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |

**Returns:** [Task&lt;Envelope&lt;IReadOnlyList&lt;RawMenuItem&gt;&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

Refused on Windows: a Windows app has no menu bar of the system's, and each window draws its own menu, if any.

<a id="E2E_Desktop_Win_WindowsDriver_MenuClickAsync_"></a>
<a id="E2E_Desktop_Win_WindowsDriver_MenuClickAsync_E2E_Desktop_MenuClickRequest_"></a>

### MenuClickAsync(MenuClickRequest)


```csharp
public Task<Envelope<Nothing>> MenuClickAsync(MenuClickRequest request)
```


Presses the menu item a path of titles names, as choosing it from the open menu does, with the menus closed. Upstream's `menuClick`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `request` | [MenuClickRequest](/api/E2E.Desktop/MenuClickRequest/) |  |

**Returns:** [Task&lt;Envelope&lt;Nothing&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

Refused on Windows.

<a id="E2E_Desktop_Win_WindowsDriver_MenuLevelAsync_"></a>
<a id="E2E_Desktop_Win_WindowsDriver_MenuLevelAsync_E2E_Desktop_MenuLevelRequest_"></a>

### MenuLevelAsync(MenuLevelRequest)


```csharp
public Task<Envelope<IReadOnlyList<RawMenuLevelItem>>> MenuLevelAsync(MenuLevelRequest request)
```


The items of one menu of an app's menu bar, the one a path of titles opens, read with the menus closed and without reading
any other menu. Upstream's `menuLevel`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `request` | [MenuLevelRequest](/api/E2E.Desktop/MenuLevelRequest/) |  |

**Returns:** [Task&lt;Envelope&lt;IReadOnlyList&lt;RawMenuLevelItem&gt;&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

Refused on Windows.

<a id="E2E_Desktop_Win_WindowsDriver_MouseDownAsync_"></a>
<a id="E2E_Desktop_Win_WindowsDriver_MouseDownAsync_E2E_Desktop_MouseDownRequest_"></a>

### MouseDownAsync(MouseDownRequest)


```csharp
public Task<Envelope<Nothing>> MouseDownAsync(MouseDownRequest request)
```


Presses a physical button down at a point without releasing it. Upstream's `mouseDown`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `request` | [MouseDownRequest](/api/E2E.Desktop/MouseDownRequest/) |  |

**Returns:** [Task&lt;Envelope&lt;Nothing&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Desktop_Win_WindowsDriver_MouseMoveAsync_"></a>
<a id="E2E_Desktop_Win_WindowsDriver_MouseMoveAsync_E2E_Desktop_MouseMoveRequest_"></a>

### MouseMoveAsync(MouseMoveRequest)


```csharp
public Task<Envelope<Nothing>> MouseMoveAsync(MouseMoveRequest request)
```


Moves the real pointer, sending drag events while the request's holder has a button down. Upstream's `mouseMove`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `request` | [MouseMoveRequest](/api/E2E.Desktop/MouseMoveRequest/) |  |

**Returns:** [Task&lt;Envelope&lt;Nothing&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Desktop_Win_WindowsDriver_MouseUpAsync_"></a>
<a id="E2E_Desktop_Win_WindowsDriver_MouseUpAsync_E2E_Desktop_MouseUpRequest_"></a>

### MouseUpAsync(MouseUpRequest)


```csharp
public Task<Envelope<Nothing>> MouseUpAsync(MouseUpRequest request)
```


Releases a button the request's holder has down, at its last point (Windows releases where the pointer is, as upstream does); one it does not hold is left alone. Upstream's `mouseUp`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `request` | [MouseUpRequest](/api/E2E.Desktop/MouseUpRequest/) |  |

**Returns:** [Task&lt;Envelope&lt;Nothing&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Desktop_Win_WindowsDriver_PointerAsync_"></a>
<a id="E2E_Desktop_Win_WindowsDriver_PointerAsync_System_Double_System_Double_System_String_System_Nullable_System_UInt32__System_Nullable_System_Int32__E2E_Desktop_PointerTarget_"></a>

### PointerAsync(double, double, string, uint?, int?, PointerTarget?)


```csharp
public Task<Envelope<Nothing>> PointerAsync(double x, double y, string kind, uint? inputId = null, int? timeoutMs = null, PointerTarget? target = null)
```


**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `x` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |
| `y` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |
| `kind` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `inputId` | [uint?](https://learn.microsoft.com/dotnet/api/system.uint32) |  |
| `timeoutMs` | [int?](https://learn.microsoft.com/dotnet/api/system.int32) |  |
| `target` | [PointerTarget](/api/E2E.Desktop/PointerTarget/) |  |

**Returns:** [Task&lt;Envelope&lt;Nothing&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

Physical pointer input at a point on screen: `tap`, `doubleTap`, `secondaryTap`, or `hover`. With a
target, no click goes once another window covers the point.

<a id="E2E_Desktop_Win_WindowsDriver_PressAsync_"></a>
<a id="E2E_Desktop_Win_WindowsDriver_PressAsync_E2E_Desktop_PressRequest_"></a>

### PressAsync(PressRequest)


```csharp
public Task<Envelope<Pressed>> PressAsync(PressRequest request)
```


**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `request` | [PressRequest](/api/E2E.Desktop/PressRequest/) |  |

**Returns:** [Task&lt;Envelope&lt;Pressed&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Desktop_Win_WindowsDriver_ProcessStarted_"></a>
<a id="E2E_Desktop_Win_WindowsDriver_ProcessStarted_System_Int32_"></a>

### ProcessStarted(int)


```csharp
public long? ProcessStarted(int pid)
```


When a process started, in microseconds since the epoch; null when it is not running.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `pid` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |

**Returns:** [long?](https://learn.microsoft.com/dotnet/api/system.int64)

<a id="E2E_Desktop_Win_WindowsDriver_ProcessesCarryingAsync_"></a>
<a id="E2E_Desktop_Win_WindowsDriver_ProcessesCarryingAsync_System_String_"></a>

### ProcessesCarryingAsync(string)


```csharp
public Task<IReadOnlyList<int>?> ProcessesCarryingAsync(string token)
```


Every process that carries the launch `token`, in its environment or its arguments; null when the processes cannot be listed.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `token` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [Task&lt;IReadOnlyList&lt;int&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

It reads every process, which takes tens of milliseconds, so it runs on a pool thread.

<a id="E2E_Desktop_Win_WindowsDriver_ReleaseClipboardAsync_"></a>
<a id="E2E_Desktop_Win_WindowsDriver_ReleaseClipboardAsync_System_UInt32_"></a>

### ReleaseClipboardAsync(uint)


```csharp
public Task<Envelope<ReleasedClipboard>> ReleaseClipboardAsync(uint holder)
```


Ends the hold of `holder` (a [ClipboardHolder](/api/E2E.Desktop/PressRequest/#E2E_Desktop_PressRequest_ClipboardHolder)) on the clipboard. Once no session holds it, the
clipboard saved before the first Copy or Cut goes back, unless something other than a session's key wrote it since. Answers whether it went
back. Never reports what the clipboard holds.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `holder` | [uint](https://learn.microsoft.com/dotnet/api/system.uint32) |  |

**Returns:** [Task&lt;Envelope&lt;ReleasedClipboard&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

Nothing is saved on Windows, so nothing goes back.

<a id="E2E_Desktop_Win_WindowsDriver_ReleasePointerAsync_"></a>
<a id="E2E_Desktop_Win_WindowsDriver_ReleasePointerAsync_System_UInt32_"></a>

### ReleasePointerAsync(uint)


```csharp
public Task<Envelope<ReleasedPointer>> ReleasePointerAsync(uint holder)
```


Releases every button `holder` still has down and forgets its pointer state. Upstream's `releasePointer`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `holder` | [uint](https://learn.microsoft.com/dotnet/api/system.uint32) |  |

**Returns:** [Task&lt;Envelope&lt;ReleasedPointer&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Desktop_Win_WindowsDriver_ReopenAsync_"></a>
<a id="E2E_Desktop_Win_WindowsDriver_ReopenAsync_System_Int32_System_Nullable_System_Int64__System_Nullable_System_UInt32__System_Int32_"></a>

### ReopenAsync(int, long?, uint?, int)


```csharp
public Task<Envelope<Reopened>> ReopenAsync(int pid, long? started, uint? inputId, int timeoutMs)
```


Sends a running app that shows no window the reopen event, as a click on its Dock icon does, without bringing it forward, and waits a
moment for the window it opens. `started` is when the attached copy started (microseconds since the epoch): a later
process given the same id is refused. `inputId` names the call, so [CancelInput(uint)](/api/E2E.Desktop/IDesktopDriver/#E2E_Desktop_IDesktopDriver_CancelInput_System_UInt32_) stops it before the event
goes. Upstream's `reopen`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `pid` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |
| `started` | [long?](https://learn.microsoft.com/dotnet/api/system.int64) |  |
| `inputId` | [uint?](https://learn.microsoft.com/dotnet/api/system.uint32) |  |
| `timeoutMs` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |

**Returns:** [Task&lt;Envelope&lt;Reopened&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

Refused on Windows.

<a id="E2E_Desktop_Win_WindowsDriver_RunningCopiesAsync_"></a>
<a id="E2E_Desktop_Win_WindowsDriver_RunningCopiesAsync_System_String_System_String_"></a>

### RunningCopiesAsync(string?, string?)


```csharp
public Task<Envelope<IReadOnlyList<RunningCopy>>> RunningCopiesAsync(string? path, string? bundleId)
```


The copies of an app that run now, for a session that attaches to one rather than launching its own. `path` is a
`.app` bundle, `bundleId` an installed app by bundle id or name. Upstream's `runningCopies`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `path` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `bundleId` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [Task&lt;Envelope&lt;IReadOnlyList&lt;RunningCopy&gt;&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

Refused on Windows: no session attaches to a running copy there.

<a id="E2E_Desktop_Win_WindowsDriver_ScreenLocked_"></a>
<a id="E2E_Desktop_Win_WindowsDriver_ScreenLocked"></a>

### ScreenLocked()


```csharp
public bool? ScreenLocked()
```


Whether the screen is locked; null when that cannot be told.

**Returns:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Desktop_Win_WindowsDriver_ScreenshotAsync_"></a>
<a id="E2E_Desktop_Win_WindowsDriver_ScreenshotAsync_E2E_Desktop_ScreenshotRequest_"></a>

### ScreenshotAsync(ScreenshotRequest)


```csharp
public Task<Envelope<ScreenshotResult>> ScreenshotAsync(ScreenshotRequest request)
```


**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `request` | [ScreenshotRequest](/api/E2E.Desktop/ScreenshotRequest/) |  |

**Returns:** [Task&lt;Envelope&lt;ScreenshotResult&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Desktop_Win_WindowsDriver_SnapshotAsync_"></a>
<a id="E2E_Desktop_Win_WindowsDriver_SnapshotAsync_E2E_Desktop_SnapshotRequest_"></a>

### SnapshotAsync(SnapshotRequest)


```csharp
public Task<Envelope<RawSnapshot>> SnapshotAsync(SnapshotRequest request)
```


**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `request` | [SnapshotRequest](/api/E2E.Desktop/SnapshotRequest/) |  |

**Returns:** [Task&lt;Envelope&lt;RawSnapshot&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

Every item of a long list the read reaches is read in order, whatever `OffscreenItems` asks.

<a id="E2E_Desktop_Win_WindowsDriver_Status_"></a>
<a id="E2E_Desktop_Win_WindowsDriver_Status"></a>

### Status()


```csharp
public DriverStatus Status()
```


**Returns:** [DriverStatus](/api/E2E.Desktop/DriverStatus/)

UI Automation and window capture need no permission on Windows.

<a id="E2E_Desktop_Win_WindowsDriver_StatusItemsAsync_"></a>
<a id="E2E_Desktop_Win_WindowsDriver_StatusItemsAsync_E2E_Desktop_StatusItemsRequest_"></a>

### StatusItemsAsync(StatusItemsRequest)


```csharp
public Task<Envelope<RawSnapshot?>> StatusItemsAsync(StatusItemsRequest request)
```


The app's status items in the menu bar, as a snapshot of their own: an `application` holding a `menubar` of one node per
item, with its open menu or the popover it shows. Null when the app shows none. Upstream's `statusItems`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `request` | [StatusItemsRequest](/api/E2E.Desktop/StatusItemsRequest/) |  |

**Returns:** [Task&lt;Envelope&lt;RawSnapshot&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

Always null on Windows: the notification area's icons are not read.
