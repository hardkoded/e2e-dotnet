---
title: "IDesktopDriver"
description: "What the driver can do: one function per native call. Port of upstream's DesktopDriver in driver.ts, whose native side is the e2e-desktop-napi crate. The imp..."
editUrl: false
prev: false
next: false
sidebar:
  label: "IDesktopDriver"
  hidden: true
---

<a id="E2E_Desktop_IDesktopDriver"></a>

Namespace: [E2E.Desktop](/api/E2E.Desktop/)


```csharp
public interface IDesktopDriver
```


What the driver can do: one function per native call. Port of upstream's `DesktopDriver` in `driver.ts`, whose native
side is the `e2e-desktop-napi` crate. The implementations are [MacOsDriver](/api/E2E.Desktop/MacOsDriver/) and [WindowsDriver](/api/E2E.Desktop.Win/WindowsDriver/);
tests script a fake one.

**Derived:** [MacOsDriver](/api/E2E.Desktop/MacOsDriver/), [WindowsDriver](/api/E2E.Desktop.Win/WindowsDriver/)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/DesktopDriver.cs)

## Properties

<a id="E2E_Desktop_IDesktopDriver_Version_"></a>
<a id="E2E_Desktop_IDesktopDriver_Version"></a>

### Version


```csharp
string Version { get; }
```


The version the driver came from.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

## Methods

<a id="E2E_Desktop_IDesktopDriver_ActAsync_"></a>
<a id="E2E_Desktop_IDesktopDriver_ActAsync_E2E_Desktop_ActRequest_"></a>

### ActAsync(ActRequest)


```csharp
Task<Envelope<Nothing>> ActAsync(ActRequest request)
```


**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `request` | [ActRequest](/api/E2E.Desktop/ActRequest/) |  |

**Returns:** [Task&lt;Envelope&lt;Nothing&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Desktop_IDesktopDriver_CancelInput_"></a>
<a id="E2E_Desktop_IDesktopDriver_CancelInput_System_UInt32_"></a>

### CancelInput(uint)


```csharp
void CancelInput(uint inputId)
```


Stops the action given `inputId`: it sends no input from then on.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `inputId` | [uint](https://learn.microsoft.com/dotnet/api/system.uint32) |  |

<a id="E2E_Desktop_IDesktopDriver_CheckComboAsync_"></a>
<a id="E2E_Desktop_IDesktopDriver_CheckComboAsync_System_String_"></a>

### CheckComboAsync(string)


```csharp
Task<Envelope<Nothing>> CheckComboAsync(string combo)
```


Fails as [PressAsync(PressRequest)](#E2E_Desktop_IDesktopDriver_PressAsync_E2E_Desktop_PressRequest_) would for a combo this Mac's keyboard layout cannot type, and sends nothing.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `combo` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [Task&lt;Envelope&lt;Nothing&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Desktop_IDesktopDriver_CloseWindowAsync_"></a>
<a id="E2E_Desktop_IDesktopDriver_CloseWindowAsync_System_Int32_System_String_System_Nullable_System_UInt32__System_Nullable_System_Int32__"></a>

### CloseWindowAsync(int, string, uint?, int?)


```csharp
Task<Envelope<Nothing>> CloseWindowAsync(int pid, string windowId, uint? inputId = null, int? timeoutMs = null)
```


Closes a window as its close button does, and answers once it left the app's windows. `inputId` names the call, so [CancelInput(uint)](#E2E_Desktop_IDesktopDriver_CancelInput_System_UInt32_) stops it before the button is pressed.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `pid` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |
| `windowId` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `inputId` | [uint?](https://learn.microsoft.com/dotnet/api/system.uint32) |  |
| `timeoutMs` | [int?](https://learn.microsoft.com/dotnet/api/system.int32) |  |

**Returns:** [Task&lt;Envelope&lt;Nothing&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Desktop_IDesktopDriver_FocusWindowAsync_"></a>
<a id="E2E_Desktop_IDesktopDriver_FocusWindowAsync_System_Int32_System_String_System_Nullable_System_UInt32__System_Nullable_System_Int32__"></a>

### FocusWindowAsync(int, string, uint?, int?)


```csharp
Task<Envelope<Nothing>> FocusWindowAsync(int pid, string windowId, uint? inputId = null, int? timeoutMs = null)
```


**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `pid` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |
| `windowId` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `inputId` | [uint?](https://learn.microsoft.com/dotnet/api/system.uint32) |  |
| `timeoutMs` | [int?](https://learn.microsoft.com/dotnet/api/system.int32) |  |

**Returns:** [Task&lt;Envelope&lt;Nothing&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Desktop_IDesktopDriver_ForgetProcess_"></a>
<a id="E2E_Desktop_IDesktopDriver_ForgetProcess_System_Int32_"></a>

### ForgetProcess(int)


```csharp
void ForgetProcess(int pid)
```


Drops the refs of a process that quit.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `pid` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |

<a id="E2E_Desktop_IDesktopDriver_InDock_"></a>
<a id="E2E_Desktop_IDesktopDriver_InDock_System_Int32_"></a>

### InDock(int)


```csharp
bool? InDock(int pid)
```


Whether the app shows in the Dock; null when no app runs as `pid`. An app that does not, such as a menu bar app, may
run with no window at all. Upstream's `inDock`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `pid` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |

**Returns:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Desktop_IDesktopDriver_InputId_"></a>
<a id="E2E_Desktop_IDesktopDriver_InputId"></a>

### InputId()


```csharp
uint InputId()
```


A fresh id for one call's input, unique across every worker thread of the process.

**Returns:** [uint](https://learn.microsoft.com/dotnet/api/system.uint32)

<a id="E2E_Desktop_IDesktopDriver_LaunchAsync_"></a>
<a id="E2E_Desktop_IDesktopDriver_LaunchAsync_E2E_Desktop_LaunchRequest_"></a>

### LaunchAsync(LaunchRequest)


```csharp
Task<Envelope<Launched>> LaunchAsync(LaunchRequest request)
```


**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `request` | [LaunchRequest](/api/E2E.Desktop/LaunchRequest/) |  |

**Returns:** [Task&lt;Envelope&lt;Launched&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Desktop_IDesktopDriver_ListWindowsAsync_"></a>
<a id="E2E_Desktop_IDesktopDriver_ListWindowsAsync_System_Int32_"></a>

### ListWindowsAsync(int)


```csharp
Task<Envelope<IReadOnlyList<RawWindow>>> ListWindowsAsync(int pid)
```


**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `pid` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |

**Returns:** [Task&lt;Envelope&lt;IReadOnlyList&lt;RawWindow&gt;&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Desktop_IDesktopDriver_MenuBarAsync_"></a>
<a id="E2E_Desktop_IDesktopDriver_MenuBarAsync_System_Int32_System_Int32_"></a>

### MenuBarAsync(int, int)


```csharp
Task<Envelope<IReadOnlyList<RawMenuItem>>> MenuBarAsync(int pid, int timeoutMs)
```


Every item of an app's menu bar, with their submenus, read with the menus closed. Upstream's `menuBar`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `pid` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |
| `timeoutMs` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |

**Returns:** [Task&lt;Envelope&lt;IReadOnlyList&lt;RawMenuItem&gt;&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Desktop_IDesktopDriver_MenuClickAsync_"></a>
<a id="E2E_Desktop_IDesktopDriver_MenuClickAsync_E2E_Desktop_MenuClickRequest_"></a>

### MenuClickAsync(MenuClickRequest)


```csharp
Task<Envelope<Nothing>> MenuClickAsync(MenuClickRequest request)
```


Presses the menu item a path of titles names, as choosing it from the open menu does, with the menus closed. Upstream's `menuClick`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `request` | [MenuClickRequest](/api/E2E.Desktop/MenuClickRequest/) |  |

**Returns:** [Task&lt;Envelope&lt;Nothing&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Desktop_IDesktopDriver_MenuLevelAsync_"></a>
<a id="E2E_Desktop_IDesktopDriver_MenuLevelAsync_E2E_Desktop_MenuLevelRequest_"></a>

### MenuLevelAsync(MenuLevelRequest)


```csharp
Task<Envelope<IReadOnlyList<RawMenuLevelItem>>> MenuLevelAsync(MenuLevelRequest request)
```


The items of one menu of an app's menu bar, the one a path of titles opens, read with the menus closed and without reading
any other menu. Upstream's `menuLevel`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `request` | [MenuLevelRequest](/api/E2E.Desktop/MenuLevelRequest/) |  |

**Returns:** [Task&lt;Envelope&lt;IReadOnlyList&lt;RawMenuLevelItem&gt;&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Desktop_IDesktopDriver_MouseDownAsync_"></a>
<a id="E2E_Desktop_IDesktopDriver_MouseDownAsync_E2E_Desktop_MouseDownRequest_"></a>

### MouseDownAsync(MouseDownRequest)


```csharp
Task<Envelope<Nothing>> MouseDownAsync(MouseDownRequest request)
```


Presses a physical button down at a point without releasing it. Upstream's `mouseDown`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `request` | [MouseDownRequest](/api/E2E.Desktop/MouseDownRequest/) |  |

**Returns:** [Task&lt;Envelope&lt;Nothing&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Desktop_IDesktopDriver_MouseMoveAsync_"></a>
<a id="E2E_Desktop_IDesktopDriver_MouseMoveAsync_E2E_Desktop_MouseMoveRequest_"></a>

### MouseMoveAsync(MouseMoveRequest)


```csharp
Task<Envelope<Nothing>> MouseMoveAsync(MouseMoveRequest request)
```


Moves the real pointer, sending drag events while the request's holder has a button down. Upstream's `mouseMove`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `request` | [MouseMoveRequest](/api/E2E.Desktop/MouseMoveRequest/) |  |

**Returns:** [Task&lt;Envelope&lt;Nothing&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Desktop_IDesktopDriver_MouseUpAsync_"></a>
<a id="E2E_Desktop_IDesktopDriver_MouseUpAsync_E2E_Desktop_MouseUpRequest_"></a>

### MouseUpAsync(MouseUpRequest)


```csharp
Task<Envelope<Nothing>> MouseUpAsync(MouseUpRequest request)
```


Releases a button the request's holder has down, at its last point (Windows releases where the pointer is, as upstream does); one it does not hold is left alone. Upstream's `mouseUp`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `request` | [MouseUpRequest](/api/E2E.Desktop/MouseUpRequest/) |  |

**Returns:** [Task&lt;Envelope&lt;Nothing&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Desktop_IDesktopDriver_PointerAsync_"></a>
<a id="E2E_Desktop_IDesktopDriver_PointerAsync_System_Double_System_Double_System_String_System_Nullable_System_UInt32__System_Nullable_System_Int32__E2E_Desktop_PointerTarget_"></a>

### PointerAsync(double, double, string, uint?, int?, PointerTarget?)


```csharp
Task<Envelope<Nothing>> PointerAsync(double x, double y, string kind, uint? inputId = null, int? timeoutMs = null, PointerTarget? target = null)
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

<a id="E2E_Desktop_IDesktopDriver_PressAsync_"></a>
<a id="E2E_Desktop_IDesktopDriver_PressAsync_E2E_Desktop_PressRequest_"></a>

### PressAsync(PressRequest)


```csharp
Task<Envelope<Pressed>> PressAsync(PressRequest request)
```


**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `request` | [PressRequest](/api/E2E.Desktop/PressRequest/) |  |

**Returns:** [Task&lt;Envelope&lt;Pressed&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Desktop_IDesktopDriver_ProcessStarted_"></a>
<a id="E2E_Desktop_IDesktopDriver_ProcessStarted_System_Int32_"></a>

### ProcessStarted(int)


```csharp
long? ProcessStarted(int pid)
```


When a process started, in microseconds since the epoch; null when it is not running.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `pid` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |

**Returns:** [long?](https://learn.microsoft.com/dotnet/api/system.int64)

<a id="E2E_Desktop_IDesktopDriver_ProcessesCarryingAsync_"></a>
<a id="E2E_Desktop_IDesktopDriver_ProcessesCarryingAsync_System_String_"></a>

### ProcessesCarryingAsync(string)


```csharp
Task<IReadOnlyList<int>?> ProcessesCarryingAsync(string token)
```


Every process that carries the launch `token`, in its environment or its arguments; null when the processes cannot be listed.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `token` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [Task&lt;IReadOnlyList&lt;int&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Desktop_IDesktopDriver_ReleaseClipboardAsync_"></a>
<a id="E2E_Desktop_IDesktopDriver_ReleaseClipboardAsync_System_UInt32_"></a>

### ReleaseClipboardAsync(uint)


```csharp
Task<Envelope<ReleasedClipboard>> ReleaseClipboardAsync(uint holder)
```


Ends the hold of `holder` (a [ClipboardHolder](/api/E2E.Desktop/PressRequest/#E2E_Desktop_PressRequest_ClipboardHolder)) on the clipboard. Once no session holds it, the
clipboard saved before the first Copy or Cut goes back, unless something other than a session's key wrote it since. Answers whether it went
back. Never reports what the clipboard holds.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `holder` | [uint](https://learn.microsoft.com/dotnet/api/system.uint32) |  |

**Returns:** [Task&lt;Envelope&lt;ReleasedClipboard&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Desktop_IDesktopDriver_ReleasePointerAsync_"></a>
<a id="E2E_Desktop_IDesktopDriver_ReleasePointerAsync_System_UInt32_"></a>

### ReleasePointerAsync(uint)


```csharp
Task<Envelope<ReleasedPointer>> ReleasePointerAsync(uint holder)
```


Releases every button `holder` still has down and forgets its pointer state. Upstream's `releasePointer`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `holder` | [uint](https://learn.microsoft.com/dotnet/api/system.uint32) |  |

**Returns:** [Task&lt;Envelope&lt;ReleasedPointer&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Desktop_IDesktopDriver_ReopenAsync_"></a>
<a id="E2E_Desktop_IDesktopDriver_ReopenAsync_System_Int32_System_Nullable_System_Int64__System_Nullable_System_UInt32__System_Int32_"></a>

### ReopenAsync(int, long?, uint?, int)


```csharp
Task<Envelope<Reopened>> ReopenAsync(int pid, long? started, uint? inputId, int timeoutMs)
```


Sends a running app that shows no window the reopen event, as a click on its Dock icon does, without bringing it forward, and waits a
moment for the window it opens. `started` is when the attached copy started (microseconds since the epoch): a later
process given the same id is refused. `inputId` names the call, so [CancelInput(uint)](#E2E_Desktop_IDesktopDriver_CancelInput_System_UInt32_) stops it before the event
goes. Upstream's `reopen`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `pid` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |
| `started` | [long?](https://learn.microsoft.com/dotnet/api/system.int64) |  |
| `inputId` | [uint?](https://learn.microsoft.com/dotnet/api/system.uint32) |  |
| `timeoutMs` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |

**Returns:** [Task&lt;Envelope&lt;Reopened&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Desktop_IDesktopDriver_RunningCopiesAsync_"></a>
<a id="E2E_Desktop_IDesktopDriver_RunningCopiesAsync_System_String_System_String_"></a>

### RunningCopiesAsync(string?, string?)


```csharp
Task<Envelope<IReadOnlyList<RunningCopy>>> RunningCopiesAsync(string? path, string? bundleId)
```


The copies of an app that run now, for a session that attaches to one rather than launching its own. `path` is a
`.app` bundle, `bundleId` an installed app by bundle id or name. Upstream's `runningCopies`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `path` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `bundleId` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [Task&lt;Envelope&lt;IReadOnlyList&lt;RunningCopy&gt;&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Desktop_IDesktopDriver_ScreenLocked_"></a>
<a id="E2E_Desktop_IDesktopDriver_ScreenLocked"></a>

### ScreenLocked()


```csharp
bool? ScreenLocked()
```


Whether the screen is locked; null when that cannot be told.

**Returns:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Desktop_IDesktopDriver_ScreenshotAsync_"></a>
<a id="E2E_Desktop_IDesktopDriver_ScreenshotAsync_E2E_Desktop_ScreenshotRequest_"></a>

### ScreenshotAsync(ScreenshotRequest)


```csharp
Task<Envelope<ScreenshotResult>> ScreenshotAsync(ScreenshotRequest request)
```


**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `request` | [ScreenshotRequest](/api/E2E.Desktop/ScreenshotRequest/) |  |

**Returns:** [Task&lt;Envelope&lt;ScreenshotResult&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Desktop_IDesktopDriver_SnapshotAsync_"></a>
<a id="E2E_Desktop_IDesktopDriver_SnapshotAsync_E2E_Desktop_SnapshotRequest_"></a>

### SnapshotAsync(SnapshotRequest)


```csharp
Task<Envelope<RawSnapshot>> SnapshotAsync(SnapshotRequest request)
```


**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `request` | [SnapshotRequest](/api/E2E.Desktop/SnapshotRequest/) |  |

**Returns:** [Task&lt;Envelope&lt;RawSnapshot&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Desktop_IDesktopDriver_Status_"></a>
<a id="E2E_Desktop_IDesktopDriver_Status"></a>

### Status()


```csharp
DriverStatus Status()
```


**Returns:** [DriverStatus](/api/E2E.Desktop/DriverStatus/)

<a id="E2E_Desktop_IDesktopDriver_StatusItemsAsync_"></a>
<a id="E2E_Desktop_IDesktopDriver_StatusItemsAsync_E2E_Desktop_StatusItemsRequest_"></a>

### StatusItemsAsync(StatusItemsRequest)


```csharp
Task<Envelope<RawSnapshot?>> StatusItemsAsync(StatusItemsRequest request)
```


The app's status items in the menu bar, as a snapshot of their own: an `application` holding a `menubar` of one node per
item, with its open menu or the popover it shows. Null when the app shows none. Upstream's `statusItems`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `request` | [StatusItemsRequest](/api/E2E.Desktop/StatusItemsRequest/) |  |

**Returns:** [Task&lt;Envelope&lt;RawSnapshot&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)
