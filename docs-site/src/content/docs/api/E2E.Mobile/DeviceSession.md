---
title: "DeviceSession"
description: "One attempt's session with the device, exposed to the runner as the contract's session. .NET-only view: upstream's engine hands the harness the AgentDeviceSu..."
editUrl: false
prev: false
next: false
sidebar:
  label: "DeviceSession"
  hidden: true
---

<a id="E2E_Mobile_DeviceSession"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public sealed class DeviceSession : IEngineSession, IAsyncDisposable, IEngineFixtureHost
```


One attempt's session with the device, exposed to the runner as the contract's session. .NET-only view: upstream's engine hands the harness
the `AgentDeviceSurface`'s methods through `defineEngine` (`observe`, `locate`, `perform`, `keyboard`,
`session` hooks, `artifacts`), and the port's [IEngineSession](/api/E2E.Engine/IEngineSession/) is that same set as one object. It holds no state of
its own beyond its `Device` fixture: every call goes to its `MobileSurface`, which owns the client, the device,
observation, locate, and input, as upstream's surface does.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEngineSession](/api/E2E.Engine/IEngineSession/), [IAsyncDisposable](https://learn.microsoft.com/dotnet/api/system.iasyncdisposable), [IEngineFixtureHost](/api/E2E.Engine/IEngineFixtureHost/)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/DeviceSession.cs)

## Properties

<a id="E2E_Mobile_DeviceSession_ActionKinds_"></a>
<a id="E2E_Mobile_DeviceSession_ActionKinds"></a>

### ActionKinds


```csharp
public IReadOnlyCollection<string> ActionKinds { get; }
```


The locator action kinds the engine declared for `PerformAsync`, by upstream's names ([Locator](/api/E2E.Engine/EngineActionKinds/#E2E_Engine_EngineActionKinds_Locator)).
The harness refuses any other kind with `UNSUPPORTED_CAPABILITY` before it resolves the node. Upstream's `actions`. The
default declares every kind, so an engine that does not narrow it keeps compiling.

**Value:** [IReadOnlyCollection&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlycollection-1)

<a id="E2E_Mobile_DeviceSession_ActionTimeout_"></a>
<a id="E2E_Mobile_DeviceSession_ActionTimeout"></a>

### ActionTimeout


```csharp
public TimeSpan ActionTimeout { get; }
```


The budget of one input (a tap or other node action, a point action, typing, a key, `back`): `actionTimeout`. Upstream passes
each call its remaining budget, `operation.timeoutMs`. The port's session calls carry no timeout, so every input gets this.

**Value:** [TimeSpan](https://learn.microsoft.com/dotnet/api/system.timespan)

<a id="E2E_Mobile_DeviceSession_AppPath_"></a>
<a id="E2E_Mobile_DeviceSession_AppPath"></a>

### AppPath


```csharp
public string? AppPath { get; }
```


The build the target's `appPath` names, as declared.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_DeviceSession_BuildPath_"></a>
<a id="E2E_Mobile_DeviceSession_BuildPath"></a>

### BuildPath


```csharp
public string? BuildPath { get; }
```


The build the target names, resolved against the project root.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_DeviceSession_CanDismissKeyboard_"></a>
<a id="E2E_Mobile_DeviceSession_CanDismissKeyboard"></a>

### CanDismissKeyboard


```csharp
public bool CanDismissKeyboard { get; }
```


Whether the engine hides an on-screen keyboard ([DismissKeyboardAsync(CancellationToken)](/api/E2E.Engine/IEngineSession/#E2E_Engine_IEngineSession_DismissKeyboardAsync_System_Threading_CancellationToken_)). The harness lists `dismissKeyboard` in the
target's verbs only for an engine that says true. .NET-only: upstream's `keyboard.dismiss` is an optional hook, and a hook that is
defined is what lists the verb; C# has no optional member to test, so this declares it. The default is false, so an engine written
before the member keeps compiling.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Mobile_DeviceSession_InstalledApp_"></a>
<a id="E2E_Mobile_DeviceSession_InstalledApp"></a>

### InstalledApp


```csharp
public string? InstalledApp { get; set; }
```


The app the build `appPath` installed, once a device provider (or the suite) has.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_DeviceSession_MeasuresViewport_"></a>
<a id="E2E_Mobile_DeviceSession_MeasuresViewport"></a>

### MeasuresViewport


```csharp
public bool MeasuresViewport { get; }
```


Whether this engine implements `ViewportIntersectionAsync`, so `ToBeInViewportAsync` can refuse before it waits for a
match. Upstream's `measuresViewport` (`engine/surface.ts`).

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Mobile_DeviceSession_Options_"></a>
<a id="E2E_Mobile_DeviceSession_Options"></a>

### Options


```csharp
public MobileOptions Options { get; }
```


**Value:** [MobileOptions](/api/E2E.Mobile/MobileOptions/)

<a id="E2E_Mobile_DeviceSession_Origin_"></a>
<a id="E2E_Mobile_DeviceSession_Origin"></a>

### Origin


```csharp
[Obsolete("Every action now carries an OperationContext: call the overload that takes one. Removed in the next release.")]
public ActionOrigin Origin { get; set; }
```


Who acts through this session when a caller does not say: the members that take no [OperationContext](/api/E2E.Engine/OperationContext/) (the ones
[IEngineSession](/api/E2E.Engine/IEngineSession/) had before it). The default is the agent's.

**Value:** [ActionOrigin](/api/E2E.Mobile/ActionOrigin/)

:::caution[Obsolete]
This API is obsolete.
:::

<a id="E2E_Mobile_DeviceSession_PinnedApp_"></a>
<a id="E2E_Mobile_DeviceSession_PinnedApp"></a>

### PinnedApp


```csharp
public string? PinnedApp { get; }
```


The app `app.open()` launches: the target's bundle id, else the app its build installed.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_DeviceSession_PointerActionKinds_"></a>
<a id="E2E_Mobile_DeviceSession_PointerActionKinds"></a>

### PointerActionKinds


```csharp
public IReadOnlyCollection<string> PointerActionKinds { get; }
```


The pointer action kinds the engine declared for `PerformAtAsync` ([Pointer](/api/E2E.Engine/EngineActionKinds/#E2E_Engine_EngineActionKinds_Pointer)), empty for an
engine with no pointer. Upstream's `pointerActions`.

**Value:** [IReadOnlyCollection&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlycollection-1)

<a id="E2E_Mobile_DeviceSession_Route_"></a>
<a id="E2E_Mobile_DeviceSession_Route"></a>

### Route


```csharp
public string Route { get; }
```


Location of the current screen: its path, query and fragment, without the origin.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_DeviceSession_Selection_"></a>
<a id="E2E_Mobile_DeviceSession_Selection"></a>

### Selection


```csharp
public DeviceSelection Selection { get; }
```


The device this worker drives: the pool's binding for its slot. Empty leaves the choice to agent-device.

**Value:** [DeviceSelection](/api/E2E.Mobile/DeviceSelection/)

## Methods

<a id="E2E_Mobile_DeviceSession_BackAsync_"></a>
<a id="E2E_Mobile_DeviceSession_BackAsync_E2E_Engine_OperationContext_System_Threading_CancellationToken_"></a>

### BackAsync(OperationContext, CancellationToken)


```csharp
public Task BackAsync(OperationContext context, CancellationToken cancellationToken)
```


**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `context` | [OperationContext](/api/E2E.Engine/OperationContext/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Mobile_DeviceSession_BackAsync_System_Threading_CancellationToken_"></a>

### BackAsync(CancellationToken)


```csharp
public Task BackAsync(CancellationToken cancellationToken)
```


**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Mobile_DeviceSession_CaptureStateAsync_"></a>
<a id="E2E_Mobile_DeviceSession_CaptureStateAsync_E2E_Engine_OperationContext_System_Threading_CancellationToken_"></a>

### CaptureStateAsync(OperationContext, CancellationToken)


```csharp
public Task<EngineStorageData> CaptureStateAsync(OperationContext context, CancellationToken cancellationToken)
```


[CaptureStateAsync(CancellationToken)](/api/E2E.Engine/IEngineSession/#E2E_Engine_IEngineSession_CaptureStateAsync_System_Threading_CancellationToken_) with `context`: upstream's `state.capture`. The default drops the context (.NET-only).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `context` | [OperationContext](/api/E2E.Engine/OperationContext/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;EngineStorageData&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Mobile_DeviceSession_ClearStateAsync_"></a>
<a id="E2E_Mobile_DeviceSession_ClearStateAsync_System_Threading_CancellationToken_"></a>

### ClearStateAsync(CancellationToken)


```csharp
public Task ClearStateAsync(CancellationToken cancellationToken)
```


Clears the pinned app's persisted state and leaves it closed: the device equivalent of a fresh context. The next `app.open()` launches it fresh. Upstream's `reset`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Mobile_DeviceSession_CloseAppAsync_"></a>
<a id="E2E_Mobile_DeviceSession_CloseAppAsync_E2E_Engine_OperationContext_System_Threading_CancellationToken_"></a>

### CloseAppAsync(OperationContext, CancellationToken)


```csharp
public Task CloseAppAsync(OperationContext context, CancellationToken cancellationToken)
```


Terminates the session's app, then ends the session. agent-device's bare `close` ends the session and
leaves the app running, so the next `OpenAppAsync` would resume it mid-flow. A close that names the
app terminates it first. The app is the pinned one when this handle launched it; after a link or device-only recovery
ended the session without launching it, only the session ends. A handle with no session open sends nothing. Upstream's
`closeApp`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `context` | [OperationContext](/api/E2E.Engine/OperationContext/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Mobile_DeviceSession_CloseAppAsync_System_Threading_CancellationToken_"></a>

### CloseAppAsync(CancellationToken)


```csharp
public Task CloseAppAsync(CancellationToken cancellationToken)
```


Terminates the session's app, then ends the session. agent-device's bare `close` ends the session and
leaves the app running, so the next `OpenAppAsync` would resume it mid-flow. A close that names the
app terminates it first. The app is the pinned one when this handle launched it; after a link or device-only recovery
ended the session without launching it, only the session ends. A handle with no session open sends nothing. Upstream's
`closeApp`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Mobile_DeviceSession_DismissKeyboardAsync_"></a>
<a id="E2E_Mobile_DeviceSession_DismissKeyboardAsync_System_Threading_CancellationToken_"></a>

### DismissKeyboardAsync(CancellationToken)


```csharp
public Task DismissKeyboardAsync(CancellationToken cancellationToken)
```


Hides the soft keyboard, so a control it covered can be reached. agent-device presses the keyboard's own
dismiss key and refuses when the keyboard has none (an iPhone), because a touch outside the keyboard is a guess
about the screen it never makes on a caller's behalf. The engine makes that guess, the way a user does and
Maestro's `hideKeyboard` does, in `DismissKeyboardByGestureAsync`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Mobile_DeviceSession_DisposeAsync_"></a>
<a id="E2E_Mobile_DeviceSession_DisposeAsync"></a>

### DisposeAsync()


```csharp
public ValueTask DisposeAsync()
```


Performs application-defined tasks associated with freeing, releasing, or
resetting unmanaged resources asynchronously.

**Returns:** [ValueTask](https://learn.microsoft.com/dotnet/api/system.threading.tasks.valuetask) — A task that represents the asynchronous dispose operation.

<a id="E2E_Mobile_DeviceSession_KeyboardShownAsync_"></a>
<a id="E2E_Mobile_DeviceSession_KeyboardShownAsync_System_Threading_CancellationToken_"></a>

### KeyboardShownAsync(CancellationToken)


```csharp
public Task<bool> KeyboardShownAsync(CancellationToken cancellationToken)
```


**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;bool&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Mobile_DeviceSession_LocateAsync_"></a>
<a id="E2E_Mobile_DeviceSession_LocateAsync_E2E_LocatorExpression_System_TimeSpan_System_Threading_CancellationToken_"></a>

### LocateAsync(LocatorExpression, TimeSpan, CancellationToken)


```csharp
public Task<IReadOnlyList<SemanticNode>> LocateAsync(LocatorExpression expression, TimeSpan timeout, CancellationToken cancellationToken)
```


Resolves a locator against the screen as it is now and returns every match in document order. Polling and strictness stay with
the harness. A screen the engine cannot read yet matches nothing, so the harness keeps polling. `timeout` is the
budget left for the resolve, which an engine uses to tell a screen that is still arriving from one that never rendered. A
waiting call's last locate can get more than its deadline leaves: as long as the slowest one it has seen, within the test timeout.
An engine ends the resolve at this budget, with `OPERATION_TIMEOUT`, and does not let a hung device hold it longer. A
`union` expression matches either branch in document order, without duplicate nodes. Engines that declare
[Location](/api/E2E.Engine/EngineCapabilities/#E2E_Engine_EngineCapabilities_Location) implement it. Upstream's `locate`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expression` | [LocatorExpression](/api/E2E/LocatorExpression/) |  |
| `timeout` | [TimeSpan](https://learn.microsoft.com/dotnet/api/system.timespan) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;IReadOnlyList&lt;SemanticNode&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Mobile_DeviceSession_ObserveAsync_"></a>
<a id="E2E_Mobile_DeviceSession_ObserveAsync_E2E_Engine_ObserveOptions_System_TimeSpan_System_Threading_CancellationToken_"></a>

### ObserveAsync(ObserveOptions?, TimeSpan, CancellationToken)


```csharp
public Task<Observation> ObserveAsync(ObserveOptions? options, TimeSpan timeout, CancellationToken cancellationToken)
```


`ObserveAsync` with `options`: upstream's
`observe(operation, { pixels, comparable })`. With [Pixels](/api/E2E.Engine/ObserveOptions/#E2E_Engine_ObserveOptions_Pixels) the observation carries the screen's
[Pixels](/api/E2E.Engine/Observation/#E2E_Engine_Observation_Pixels), taken under the same budget as the tree. An engine that takes none returns the tree alone, and the
default does (.NET-only: it keeps the engines that capture no pixels compiling).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [ObserveOptions](/api/E2E.Engine/ObserveOptions/) |  |
| `timeout` | [TimeSpan](https://learn.microsoft.com/dotnet/api/system.timespan) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;Observation&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Mobile_DeviceSession_ObserveAsync_System_Threading_CancellationToken_"></a>

### ObserveAsync(CancellationToken)


```csharp
public Task<Observation> ObserveAsync(CancellationToken cancellationToken)
```


**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;Observation&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Mobile_DeviceSession_ObserveAsync_System_TimeSpan_System_Threading_CancellationToken_"></a>

### ObserveAsync(TimeSpan, CancellationToken)


```csharp
public Task<Observation> ObserveAsync(TimeSpan timeout, CancellationToken cancellationToken)
```


[ObserveAsync(CancellationToken)](/api/E2E.Engine/IEngineSession/#E2E_Engine_IEngineSession_ObserveAsync_System_Threading_CancellationToken_) within `timeout`, the operation budget left for the read: upstream's
`observe(operation)`, whose `operation.timeoutMs` bounds every device command of the observation. An engine that bounds
its reads overrides it and ends the read at the budget with `OPERATION_TIMEOUT`; the default drops the budget and observes
as [ObserveAsync(CancellationToken)](/api/E2E.Engine/IEngineSession/#E2E_Engine_IEngineSession_ObserveAsync_System_Threading_CancellationToken_) does (.NET-only: it keeps the engines that bound nothing compiling).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `timeout` | [TimeSpan](https://learn.microsoft.com/dotnet/api/system.timespan) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;Observation&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Mobile_DeviceSession_OpenAsync_"></a>
<a id="E2E_Mobile_DeviceSession_OpenAsync_System_String_System_Threading_CancellationToken_"></a>

### OpenAsync(string, CancellationToken)


```csharp
public Task OpenAsync(string url, CancellationToken cancellationToken)
```


**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `url` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Mobile_DeviceSession_OpenLinkAsync_"></a>
<a id="E2E_Mobile_DeviceSession_OpenLinkAsync_System_String_E2E_Engine_OperationContext_System_Threading_CancellationToken_"></a>

### OpenLinkAsync(string, OperationContext, CancellationToken)


```csharp
public Task OpenLinkAsync(string url, OperationContext context, CancellationToken cancellationToken)
```


Opens a link in the app under test, as a deep link or a universal link would: `Screen.NavigateAsync(path)` on a target that declares
`app.linkBase` lands here with the link joined and its scheme checked. Engines that declare [OpenLink](/api/E2E.Engine/EngineCapabilities/#E2E_Engine_EngineCapabilities_OpenLink)
implement it. Upstream's `session.openLink`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `url` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `context` | [OperationContext](/api/E2E.Engine/OperationContext/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Mobile_DeviceSession_PerformAsync_"></a>
<a id="E2E_Mobile_DeviceSession_PerformAsync_E2E_Engine_SemanticNode_E2E_Engine_LocatorAction_E2E_Engine_OperationContext_System_Threading_CancellationToken_"></a>

### PerformAsync(SemanticNode, LocatorAction, OperationContext, CancellationToken)


```csharp
public Task PerformAsync(SemanticNode node, LocatorAction action, OperationContext context, CancellationToken cancellationToken)
```


`PerformAsync` with `context`, who acts: upstream's
`perform(ref, action, operation)`. An engine that acts differently for a test's step than for the agent (a device that settles
only for the agent) overrides it. The default drops the context (.NET-only: it keeps the engines that ignore it compiling, as upstream's
web and document engines do).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `node` | [SemanticNode](/api/E2E.Engine/SemanticNode/) |  |
| `action` | [LocatorAction](/api/E2E.Engine/LocatorAction/) |  |
| `context` | [OperationContext](/api/E2E.Engine/OperationContext/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Mobile_DeviceSession_PerformAsync_E2E_Engine_SemanticNode_E2E_Engine_LocatorAction_System_Threading_CancellationToken_"></a>

### PerformAsync(SemanticNode, LocatorAction, CancellationToken)


```csharp
public Task PerformAsync(SemanticNode node, LocatorAction action, CancellationToken cancellationToken)
```


**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `node` | [SemanticNode](/api/E2E.Engine/SemanticNode/) |  |
| `action` | [LocatorAction](/api/E2E.Engine/LocatorAction/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Mobile_DeviceSession_PerformAtAsync_"></a>
<a id="E2E_Mobile_DeviceSession_PerformAtAsync_E2E_Engine_Point_E2E_Engine_PointerAction_E2E_Engine_OperationContext_System_Threading_CancellationToken_"></a>

### PerformAtAsync(Point, PointerAction, OperationContext, CancellationToken)


```csharp
public Task PerformAtAsync(Point point, PointerAction action, OperationContext context, CancellationToken cancellationToken)
```


`PerformAtAsync` with `context`: upstream's
`performAt(point, action, operation)`. The default drops the context, as `PerformAsync` does.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `point` | [Point](/api/E2E.Engine/Point/) |  |
| `action` | [PointerAction](/api/E2E.Engine/PointerAction/) |  |
| `context` | [OperationContext](/api/E2E.Engine/OperationContext/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Mobile_DeviceSession_PerformAtAsync_E2E_Engine_Point_E2E_Engine_PointerAction_System_Threading_CancellationToken_"></a>

### PerformAtAsync(Point, PointerAction, CancellationToken)


```csharp
public Task PerformAtAsync(Point point, PointerAction action, CancellationToken cancellationToken)
```


Carries out one pointer action at a viewport point, with no node behind it. Engines that declare pointer actions implement it.
Upstream's `performAt`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `point` | [Point](/api/E2E.Engine/Point/) |  |
| `action` | [PointerAction](/api/E2E.Engine/PointerAction/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Mobile_DeviceSession_PressAsync_"></a>
<a id="E2E_Mobile_DeviceSession_PressAsync_System_String_System_Threading_CancellationToken_"></a>

### PressAsync(string, CancellationToken)


```csharp
public Task PressAsync(string key, CancellationToken cancellationToken)
```


Sends a key to whatever holds focus. The harness has already validated the key.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `key` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Mobile_DeviceSession_RestartAsync_"></a>
<a id="E2E_Mobile_DeviceSession_RestartAsync_E2E_Engine_OperationContext_System_Threading_CancellationToken_"></a>

### RestartAsync(OperationContext, CancellationToken)


```csharp
public Task RestartAsync(OperationContext operation, CancellationToken cancellationToken)
```


`app.open()`: `RestartAsync` under the call's budget, which bounds the launch and
the initial accessibility snapshot. Upstream's `openRequestedApp` under `operate`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `operation` | [OperationContext](/api/E2E.Engine/OperationContext/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Mobile_DeviceSession_RestartAsync_System_Threading_CancellationToken_"></a>

### RestartAsync(CancellationToken)


```csharp
public Task RestartAsync(CancellationToken cancellationToken)
```


Launches the pinned app fresh: the device's "recreate the context".

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Mobile_DeviceSession_RestoreStateAsync_"></a>
<a id="E2E_Mobile_DeviceSession_RestoreStateAsync_E2E_EngineStorageData_E2E_Engine_OperationContext_System_Threading_CancellationToken_"></a>

### RestoreStateAsync(EngineStorageData, OperationContext, CancellationToken)


```csharp
public Task RestoreStateAsync(EngineStorageData state, OperationContext context, CancellationToken cancellationToken)
```


`RestoreStateAsync` with `context`: upstream's `state.restore`. The default drops the context (.NET-only).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `state` | [EngineStorageData](/api/E2E/EngineStorageData/) |  |
| `context` | [OperationContext](/api/E2E.Engine/OperationContext/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Mobile_DeviceSession_ScreenshotAsync_"></a>
<a id="E2E_Mobile_DeviceSession_ScreenshotAsync_System_Threading_CancellationToken_"></a>

### ScreenshotAsync(CancellationToken)


```csharp
public Task<EngineScreenshot> ScreenshotAsync(CancellationToken cancellationToken)
```


Captures the viewport as a PNG for `toHaveScreenshot`, with animations stopped, the text caret hidden,
and every secure field covered before the image leaves the engine. Engines that declare
[Screenshot](/api/E2E.Engine/EngineCapabilities/#E2E_Engine_EngineCapabilities_Screenshot) implement it.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;EngineScreenshot&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Mobile_DeviceSession_ScreenshotAsync_System_TimeSpan_System_Threading_CancellationToken_"></a>

### ScreenshotAsync(TimeSpan, CancellationToken)


```csharp
public Task<EngineScreenshot> ScreenshotAsync(TimeSpan timeout, CancellationToken cancellationToken)
```


[ScreenshotAsync(CancellationToken)](/api/E2E.Engine/IEngineSession/#E2E_Engine_IEngineSession_ScreenshotAsync_System_Threading_CancellationToken_) within `timeout`, the operation budget left for the capture
(upstream's `operation.timeoutMs`). An engine that bounds its reads overrides it and ends the capture at the budget with
`OPERATION_TIMEOUT`; the default passes it on as the call's timeout (.NET-only, as `ObserveAsync`).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `timeout` | [TimeSpan](https://learn.microsoft.com/dotnet/api/system.timespan) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;EngineScreenshot&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Mobile_DeviceSession_ScreenshotBlobAsync_"></a>
<a id="E2E_Mobile_DeviceSession_ScreenshotBlobAsync_E2E_Engine_EngineScreenshotOptions_E2E_Engine_OperationContext_System_Threading_CancellationToken_"></a>

### ScreenshotBlobAsync(EngineScreenshotOptions?, OperationContext, CancellationToken)


```csharp
public Task<Blob?> ScreenshotBlobAsync(EngineScreenshotOptions? options, OperationContext context, CancellationToken cancellationToken)
```


The redacted screenshot as a PNG [Blob](/api/E2E.Engine/Blob/), for the session to number, name, and write: upstream's `artifacts.screenshot(options, call)`.
.NET-only member beside the path-returning overloads; null (the default) says the engine has only those, and the handle adapter reads the file
they write instead.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [EngineScreenshotOptions](/api/E2E.Engine/EngineScreenshotOptions/) |  |
| `context` | [OperationContext](/api/E2E.Engine/OperationContext/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;Blob&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Mobile_DeviceSession_ScrollToAsync_"></a>
<a id="E2E_Mobile_DeviceSession_ScrollToAsync_E2E_Engine_ScrollEdge_E2E_Engine_OperationContext_System_Threading_CancellationToken_"></a>

### ScrollToAsync(ScrollEdge, OperationContext, CancellationToken)


```csharp
public Task ScrollToAsync(ScrollEdge edge, OperationContext context, CancellationToken cancellationToken)
```


[LocatorAction.ScrollTo](/api/E2E.Engine/LocatorAction.ScrollTo/) on the screen: upstream's `perform(rootRef, scrollTo, operation)` on the observation root,
which is [RootId](/api/E2E.Mobile/SnapshotProjection/#E2E_Mobile_SnapshotProjection_RootId).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `edge` | [ScrollEdge](/api/E2E.Engine/ScrollEdge/) |  |
| `context` | [OperationContext](/api/E2E.Engine/OperationContext/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Mobile_DeviceSession_StartVideoAsync_"></a>
<a id="E2E_Mobile_DeviceSession_StartVideoAsync_System_Threading_CancellationToken_"></a>

### StartVideoAsync(CancellationToken)


```csharp
public Task StartVideoAsync(CancellationToken cancellationToken)
```


Starts recording the surface. Engines that declare [Video](/api/E2E.Engine/EngineCapabilities/#E2E_Engine_EngineCapabilities_Video) implement it. An attempt may
start and stop more than once, never overlapping: the runner calls it for the attempt's video and for each
`Screen.StartRecordingAsync()`, and moves the files a stop returns before the next start. A surface with nothing
to show yet, such as one with no page open, may defer the capture until it does. Upstream's `startVideo`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Mobile_DeviceSession_StopVideoAsync_"></a>
<a id="E2E_Mobile_DeviceSession_StopVideoAsync_System_Threading_CancellationToken_"></a>

### StopVideoAsync(CancellationToken)


```csharp
public Task<IReadOnlyList<VideoSegment>> StopVideoAsync(CancellationToken cancellationToken)
```


Stops the recording and returns the segments written, in order: files in the attempt's `video` directory, or
links to recordings a hosted service keeps. Engines that declare [Video](/api/E2E.Engine/EngineCapabilities/#E2E_Engine_EngineCapabilities_Video) implement
it. Upstream's `stopVideo`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;IReadOnlyList&lt;VideoSegment&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Mobile_DeviceSession_SwipeAsync_"></a>
<a id="E2E_Mobile_DeviceSession_SwipeAsync_E2E_Engine_LocatorAction_Swipe_E2E_Engine_OperationContext_System_Threading_CancellationToken_"></a>

### SwipeAsync(Swipe, OperationContext, CancellationToken)


```csharp
public Task SwipeAsync(LocatorAction.Swipe swipe, OperationContext context, CancellationToken cancellationToken)
```


The viewport swipe: upstream's `session.swipe(action, operation)`, through `perform(root, swipe)`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `swipe` | [LocatorAction.Swipe](/api/E2E.Engine/LocatorAction.Swipe/) |  |
| `context` | [OperationContext](/api/E2E.Engine/OperationContext/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Mobile_DeviceSession_SwipeAsync_E2E_Engine_LocatorAction_Swipe_System_Threading_CancellationToken_"></a>

### SwipeAsync(Swipe, CancellationToken)


```csharp
public Task SwipeAsync(LocatorAction.Swipe swipe, CancellationToken cancellationToken)
```


Scrolls the viewport, or the scroll container under it: upstream's `session.swipe(action, operation)`, whose action is the
distance and duration of the gesture. Engines that declare [Scroll](/api/E2E.Engine/EngineCapabilities/#E2E_Engine_EngineCapabilities_Scroll) implement it.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `swipe` | [LocatorAction.Swipe](/api/E2E.Engine/LocatorAction.Swipe/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Mobile_DeviceSession_TypeTextAsync_"></a>
<a id="E2E_Mobile_DeviceSession_TypeTextAsync_System_String_System_Boolean_System_Threading_CancellationToken_"></a>

### TypeTextAsync(string, bool, CancellationToken)


```csharp
public Task TypeTextAsync(string text, bool replace, CancellationToken cancellationToken)
```


Types `text` into whatever holds focus, with no node resolved: how a field the tree does not list (drawn on a
canvas, flattened out of a platform's tree) gets its text after a tap gave it focus. With `replace` the field's
value is cleared first, select all and delete. An engine that finds nothing that takes text focused refuses with
`NOT_ACTIONABLE`. Engines that declare [Keyboard](/api/E2E.Engine/EngineCapabilities/#E2E_Engine_EngineCapabilities_Keyboard) implement it; the default refuses with
`UNSUPPORTED_CAPABILITY` (.NET-only: it keeps an engine written before the member compiling). Upstream's `keyboard.type`,
with `PressAsync` its `keyboard.press`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `text` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `replace` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Mobile_DeviceSession_ViewportAsync_"></a>
<a id="E2E_Mobile_DeviceSession_ViewportAsync_System_Threading_CancellationToken_"></a>

### ViewportAsync(CancellationToken)


```csharp
public Task<ViewportSize> ViewportAsync(CancellationToken cancellationToken)
```


Reads the screen size in the coordinate space of screen taps under one `screen.viewport` budget shared by the snapshot and the
viewport probe (upstream's `AgentDeviceSurface.viewport`). It binds no generation, so refs of an earlier observation stay valid.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;ViewportSize&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Mobile_DeviceSession_ViewportAsync_System_TimeSpan_System_Threading_CancellationToken_"></a>

### ViewportAsync(TimeSpan, CancellationToken)


```csharp
public Task<ViewportSize> ViewportAsync(TimeSpan timeout, CancellationToken cancellationToken)
```


[ViewportAsync(CancellationToken)](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) under the operation budget `timeout` (upstream's `viewport(operation, budget)`).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `timeout` | [TimeSpan](https://learn.microsoft.com/dotnet/api/system.timespan) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;ViewportSize&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Mobile_DeviceSession_ViewportIntersectionAsync_"></a>
<a id="E2E_Mobile_DeviceSession_ViewportIntersectionAsync_E2E_Engine_SemanticNode_E2E_Engine_OperationContext_System_Threading_CancellationToken_"></a>

### ViewportIntersectionAsync(SemanticNode, OperationContext, CancellationToken)


```csharp
public Task<ViewportIntersection> ViewportIntersectionAsync(SemanticNode node, OperationContext context, CancellationToken cancellationToken)
```


Measures how much of a node this engine minted is inside the viewport, for `ToBeInViewportAsync`, without scrolling or changing app
state. Throw `NODE_STALE` if the node no longer binds, and `UNSUPPORTED_CAPABILITY` for a node whose geometry the platform does
not report. Engines that declare [ViewportIntersection](/api/E2E.Engine/EngineCapabilities/#E2E_Engine_EngineCapabilities_ViewportIntersection) implement it; the default refuses with
`UNSUPPORTED_CAPABILITY`. Upstream's `viewportIntersection(ref, operation)`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `node` | [SemanticNode](/api/E2E.Engine/SemanticNode/) |  |
| `context` | [OperationContext](/api/E2E.Engine/OperationContext/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;ViewportIntersection&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)
