---
title: "ElectronSession"
description: "One attempt's session with the Electron app, exposed to the runner as the contract's session. .NET-only adapter: upstream's engine hands the harness the Elec..."
editUrl: false
prev: false
next: false
sidebar:
  label: "ElectronSession"
  hidden: true
---

<a id="E2E_Electron_ElectronSession"></a>

Namespace: [E2E.Electron](/api/E2E.Electron/)


```csharp
public sealed class ElectronSession : IEngineSession, IAsyncDisposable, IEngineFixtureHost
```


One attempt's session with the Electron app, exposed to the runner as the contract's session. .NET-only adapter: upstream's engine hands the
harness the `ElectronSurface`'s methods through `defineEngine` (`observe`, `locate`, `perform`, `keyboard`,
`session.restart`, `artifacts.screenshot`), and the port's [IEngineSession](/api/E2E.Engine/IEngineSession/) is that same set as one object. It holds no
state of its own: every call goes to its `ElectronSurface`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEngineSession](/api/E2E.Engine/IEngineSession/), [IAsyncDisposable](https://learn.microsoft.com/dotnet/api/system.iasyncdisposable), [IEngineFixtureHost](/api/E2E.Engine/IEngineFixtureHost/)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/Session.cs)

## Properties

<a id="E2E_Electron_ElectronSession_ActionKinds_"></a>
<a id="E2E_Electron_ElectronSession_ActionKinds"></a>

### ActionKinds


```csharp
public IReadOnlyCollection<string> ActionKinds { get; }
```


The locator action kinds the engine declared for `PerformAsync`, by upstream's names ([Locator](/api/E2E.Engine/EngineActionKinds/#E2E_Engine_EngineActionKinds_Locator)).
The harness refuses any other kind with `UNSUPPORTED_CAPABILITY` before it resolves the node. Upstream's `actions`. The
default declares every kind, so an engine that does not narrow it keeps compiling.

**Value:** [IReadOnlyCollection&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlycollection-1)

<a id="E2E_Electron_ElectronSession_Electron_"></a>
<a id="E2E_Electron_ElectronSession_Electron"></a>

### Electron


```csharp
public Electron Electron { get; }
```


The `electron` fixture of this session.

**Value:** [Electron](/api/E2E.Electron/Electron/)

<a id="E2E_Electron_ElectronSession_MeasuresViewport_"></a>
<a id="E2E_Electron_ElectronSession_MeasuresViewport"></a>

### MeasuresViewport


```csharp
public bool MeasuresViewport { get; }
```


Whether this engine implements `ViewportIntersectionAsync`, so `ToBeInViewportAsync` can refuse before it waits for a
match. Upstream's `measuresViewport` (`engine/surface.ts`).

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Electron_ElectronSession_PointerActionKinds_"></a>
<a id="E2E_Electron_ElectronSession_PointerActionKinds"></a>

### PointerActionKinds


```csharp
public IReadOnlyCollection<string> PointerActionKinds { get; }
```


The pointer action kinds the engine declared for `PerformAtAsync` ([Pointer](/api/E2E.Engine/EngineActionKinds/#E2E_Engine_EngineActionKinds_Pointer)), empty for an
engine with no pointer. Upstream's `pointerActions`.

**Value:** [IReadOnlyCollection&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlycollection-1)

<a id="E2E_Electron_ElectronSession_Route_"></a>
<a id="E2E_Electron_ElectronSession_Route"></a>

### Route


```csharp
public string Route { get; }
```


Location of the current screen: its path, query and fragment, without the origin.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

## Methods

<a id="E2E_Electron_ElectronSession_ActivateScreenAsync_"></a>
<a id="E2E_Electron_ElectronSession_ActivateScreenAsync_System_String_E2E_Engine_OperationContext_System_Threading_CancellationToken_"></a>

### ActivateScreenAsync(string, OperationContext, CancellationToken)


```csharp
public Task ActivateScreenAsync(string id, OperationContext context, CancellationToken cancellationToken)
```


Makes a screen the active one ([Activate](/api/E2E.Engine/EngineScreensSpec/#E2E_Engine_EngineScreensSpec_Activate)); see `ScreensAsync`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `id` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `context` | [OperationContext](/api/E2E.Engine/OperationContext/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_ElectronSession_BackAsync_"></a>
<a id="E2E_Electron_ElectronSession_BackAsync_E2E_Engine_OperationContext_System_Threading_CancellationToken_"></a>

### BackAsync(OperationContext, CancellationToken)


```csharp
public Task BackAsync(OperationContext context, CancellationToken cancellationToken)
```


[BackAsync(CancellationToken)](/api/E2E.Engine/IEngineSession/#E2E_Engine_IEngineSession_BackAsync_System_Threading_CancellationToken_) with `context`: upstream's `back(operation)`. The default drops the
context, as `PerformAsync` does.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `context` | [OperationContext](/api/E2E.Engine/OperationContext/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_ElectronSession_BackAsync_System_Threading_CancellationToken_"></a>

### BackAsync(CancellationToken)


```csharp
public Task BackAsync(CancellationToken cancellationToken)
```


Goes back one entry in the session history. With no earlier entry it does nothing.
Engines that declare [History](/api/E2E.Engine/EngineCapabilities/#E2E_Engine_EngineCapabilities_History) implement it.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_ElectronSession_ClearStateAsync_"></a>
<a id="E2E_Electron_ElectronSession_ClearStateAsync_E2E_Engine_OperationContext_System_Threading_CancellationToken_"></a>

### ClearStateAsync(OperationContext, CancellationToken)


```csharp
public Task ClearStateAsync(OperationContext context, CancellationToken cancellationToken)
```


[ClearStateAsync(CancellationToken)](/api/E2E.Engine/IEngineSession/#E2E_Engine_IEngineSession_ClearStateAsync_System_Threading_CancellationToken_) with `context`: upstream's `session.reset`. The default drops the context (.NET-only).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `context` | [OperationContext](/api/E2E.Engine/OperationContext/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_ElectronSession_ClearStateAsync_System_Threading_CancellationToken_"></a>

### ClearStateAsync(CancellationToken)


```csharp
public Task ClearStateAsync(CancellationToken cancellationToken)
```


Discards cookies, storage, and history, and opens a blank document.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_ElectronSession_CloseScreenAsync_"></a>
<a id="E2E_Electron_ElectronSession_CloseScreenAsync_System_String_E2E_Engine_OperationContext_System_Threading_CancellationToken_"></a>

### CloseScreenAsync(string, OperationContext, CancellationToken)


```csharp
public Task CloseScreenAsync(string id, OperationContext context, CancellationToken cancellationToken)
```


Closes a screen ([Close](/api/E2E.Engine/EngineScreensSpec/#E2E_Engine_EngineScreensSpec_Close)); see `ScreensAsync`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `id` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `context` | [OperationContext](/api/E2E.Engine/OperationContext/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_ElectronSession_CloseTabAsync_"></a>
<a id="E2E_Electron_ElectronSession_CloseTabAsync_System_Int32_E2E_Engine_OperationContext_System_Threading_CancellationToken_"></a>

### CloseTabAsync(int, OperationContext, CancellationToken)


```csharp
public Task CloseTabAsync(int index, OperationContext context, CancellationToken cancellationToken)
```


Closes the open tab at `index`, counted as `SwitchTabAsync` counts
them. When it was the tab shown, the engine shows another, such as the tab that opened it. An index with no open tab, or the last open
tab, is an `ACTION_FAILED` the model reads. Engines that declare [CloseTab](/api/E2E.Engine/EngineCapabilities/#E2E_Engine_EngineCapabilities_CloseTab) implement it.
Upstream's `session.closeTab`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `index` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |
| `context` | [OperationContext](/api/E2E.Engine/OperationContext/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_ElectronSession_DisposeAsync_"></a>
<a id="E2E_Electron_ElectronSession_DisposeAsync"></a>

### DisposeAsync()


```csharp
public ValueTask DisposeAsync()
```


Ends this attempt: the app the attempt launched is quit, and its data removed. Upstream's `endAttempt` then `dispose`.

**Returns:** [ValueTask](https://learn.microsoft.com/dotnet/api/system.threading.tasks.valuetask)

<a id="E2E_Electron_ElectronSession_LocateAsync_"></a>
<a id="E2E_Electron_ElectronSession_LocateAsync_E2E_LocatorExpression_System_TimeSpan_E2E_Engine_OperationContext_System_Threading_CancellationToken_"></a>

### LocateAsync(LocatorExpression, TimeSpan, OperationContext, CancellationToken)


```csharp
public Task<IReadOnlyList<SemanticNode>> LocateAsync(LocatorExpression expression, TimeSpan timeout, OperationContext context, CancellationToken cancellationToken)
```


`LocateAsync` with `context`: upstream's `locate(expression, operation)`. The default drops the context (.NET-only).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expression` | [LocatorExpression](/api/E2E/LocatorExpression/) |  |
| `timeout` | [TimeSpan](https://learn.microsoft.com/dotnet/api/system.timespan) |  |
| `context` | [OperationContext](/api/E2E.Engine/OperationContext/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;IReadOnlyList&lt;SemanticNode&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Electron_ElectronSession_LocateAsync_E2E_LocatorExpression_System_TimeSpan_System_Threading_CancellationToken_"></a>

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

<a id="E2E_Electron_ElectronSession_ObserveAsync_"></a>
<a id="E2E_Electron_ElectronSession_ObserveAsync_E2E_Engine_ObserveOptions_System_TimeSpan_E2E_Engine_OperationContext_System_Threading_CancellationToken_"></a>

### ObserveAsync(ObserveOptions?, TimeSpan, OperationContext, CancellationToken)


```csharp
public Task<Observation> ObserveAsync(ObserveOptions? options, TimeSpan timeout, OperationContext context, CancellationToken cancellationToken)
```


`ObserveAsync` with `context`: upstream's `observe(operation, { pixels, comparable })`. The default drops the context (.NET-only).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [ObserveOptions](/api/E2E.Engine/ObserveOptions/) |  |
| `timeout` | [TimeSpan](https://learn.microsoft.com/dotnet/api/system.timespan) |  |
| `context` | [OperationContext](/api/E2E.Engine/OperationContext/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;Observation&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Electron_ElectronSession_ObserveAsync_E2E_Engine_ObserveOptions_System_TimeSpan_System_Threading_CancellationToken_"></a>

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

<a id="E2E_Electron_ElectronSession_ObserveAsync_E2E_Engine_OperationContext_System_Threading_CancellationToken_"></a>

### ObserveAsync(OperationContext, CancellationToken)


```csharp
public Task<Observation> ObserveAsync(OperationContext context, CancellationToken cancellationToken)
```


[ObserveAsync(CancellationToken)](/api/E2E.Engine/IEngineSession/#E2E_Engine_IEngineSession_ObserveAsync_System_Threading_CancellationToken_) with `context`: upstream's `observe(operation)`. The default drops the context (.NET-only).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `context` | [OperationContext](/api/E2E.Engine/OperationContext/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;Observation&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Electron_ElectronSession_ObserveAsync_System_Threading_CancellationToken_"></a>

### ObserveAsync(CancellationToken)


```csharp
public Task<Observation> ObserveAsync(CancellationToken cancellationToken)
```


**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;Observation&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Electron_ElectronSession_ObserveAsync_System_TimeSpan_E2E_Engine_OperationContext_System_Threading_CancellationToken_"></a>

### ObserveAsync(TimeSpan, OperationContext, CancellationToken)


```csharp
public Task<Observation> ObserveAsync(TimeSpan timeout, OperationContext context, CancellationToken cancellationToken)
```


`ObserveAsync` with `context`: upstream's `observe(operation)` with its `operation.timeoutMs`. The default drops the context (.NET-only).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `timeout` | [TimeSpan](https://learn.microsoft.com/dotnet/api/system.timespan) |  |
| `context` | [OperationContext](/api/E2E.Engine/OperationContext/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;Observation&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Electron_ElectronSession_ObserveAsync_System_TimeSpan_System_Threading_CancellationToken_"></a>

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

<a id="E2E_Electron_ElectronSession_OpenAsync_"></a>
<a id="E2E_Electron_ElectronSession_OpenAsync_System_String_E2E_Engine_OperationContext_System_Threading_CancellationToken_"></a>

### OpenAsync(string, OperationContext, CancellationToken)


```csharp
public Task OpenAsync(string url, OperationContext context, CancellationToken cancellationToken)
```


`OpenAsync` with `context`: upstream's `session.open`. The default drops the context, as `PerformAsync` does (.NET-only: it keeps the engines that ignore it compiling).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `url` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `context` | [OperationContext](/api/E2E.Engine/OperationContext/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_ElectronSession_OpenAsync_System_String_System_Threading_CancellationToken_"></a>

### OpenAsync(string, CancellationToken)


```csharp
public Task OpenAsync(string url, CancellationToken cancellationToken)
```


An Electron app has no URL: `app.open()` is the fresh launch of the target's app, which the runner serves with `restart`
upstream and the port with `OpenAsync`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `url` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_ElectronSession_PerformAsync_"></a>
<a id="E2E_Electron_ElectronSession_PerformAsync_E2E_Engine_SemanticNode_E2E_Engine_LocatorAction_E2E_Engine_OperationContext_System_Threading_CancellationToken_"></a>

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

<a id="E2E_Electron_ElectronSession_PerformAsync_E2E_Engine_SemanticNode_E2E_Engine_LocatorAction_System_Threading_CancellationToken_"></a>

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

<a id="E2E_Electron_ElectronSession_PerformAtAsync_"></a>
<a id="E2E_Electron_ElectronSession_PerformAtAsync_E2E_Engine_Point_E2E_Engine_PointerAction_E2E_Engine_OperationContext_System_Threading_CancellationToken_"></a>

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

<a id="E2E_Electron_ElectronSession_PerformAtAsync_E2E_Engine_Point_E2E_Engine_PointerAction_System_Threading_CancellationToken_"></a>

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

<a id="E2E_Electron_ElectronSession_PressAsync_"></a>
<a id="E2E_Electron_ElectronSession_PressAsync_System_String_E2E_Engine_OperationContext_System_Threading_CancellationToken_"></a>

### PressAsync(string, OperationContext, CancellationToken)


```csharp
public Task PressAsync(string key, OperationContext context, CancellationToken cancellationToken)
```


`PressAsync` with `context`: upstream's `keyboard.press(key, operation)`. The default drops the context (.NET-only).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `key` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `context` | [OperationContext](/api/E2E.Engine/OperationContext/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_ElectronSession_PressAsync_System_String_System_Threading_CancellationToken_"></a>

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

<a id="E2E_Electron_ElectronSession_ReadStyleAsync_"></a>
<a id="E2E_Electron_ElectronSession_ReadStyleAsync_E2E_Engine_SemanticNode_System_Collections_Generic_IReadOnlyList_System_String__E2E_Engine_OperationContext_System_Threading_CancellationToken_"></a>

### `ReadStyleAsync(SemanticNode, IReadOnlyList<string>, OperationContext, CancellationToken)`


```csharp
public Task<IReadOnlyDictionary<string, string>> ReadStyleAsync(SemanticNode node, IReadOnlyList<string> properties, OperationContext context, CancellationToken cancellationToken)
```


Reads only the requested, allow-listed rendered properties ([ComputedStyleProperties](/api/E2E.Engine/ComputedStyles/#E2E_Engine_ComputedStyles_ComputedStyleProperties)) of a node this engine
minted, without changing app state, and returns a string for every property requested. Throw `NODE_STALE` if the node no longer
binds. The harness redacts the values before a tool sees them. Engines that declare [ComputedStyle](/api/E2E.Engine/EngineCapabilities/#E2E_Engine_EngineCapabilities_ComputedStyle)
implement it; the default refuses with `UNSUPPORTED_CAPABILITY`. Upstream's `readStyle(ref, properties, operation)`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `node` | [SemanticNode](/api/E2E.Engine/SemanticNode/) |  |
| `properties` | [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1) |  |
| `context` | [OperationContext](/api/E2E.Engine/OperationContext/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;IReadOnlyDictionary&lt;string, string&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Electron_ElectronSession_RestartAsync_"></a>
<a id="E2E_Electron_ElectronSession_RestartAsync_E2E_Engine_OperationContext_System_Threading_CancellationToken_"></a>

### RestartAsync(OperationContext, CancellationToken)


```csharp
public Task RestartAsync(OperationContext context, CancellationToken cancellationToken)
```


[RestartAsync(CancellationToken)](/api/E2E.Engine/IEngineSession/#E2E_Engine_IEngineSession_RestartAsync_System_Threading_CancellationToken_) with `context`: upstream's `session.restart`. The default drops the context (.NET-only).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `context` | [OperationContext](/api/E2E.Engine/OperationContext/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_ElectronSession_RestartAsync_System_Threading_CancellationToken_"></a>

### RestartAsync(CancellationToken)


```csharp
public Task RestartAsync(CancellationToken cancellationToken)
```


Closes the current document and opens a blank one, keeping cookies and storage.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_ElectronSession_ScreensAsync_"></a>
<a id="E2E_Electron_ElectronSession_ScreensAsync_E2E_Engine_OperationContext_System_Threading_CancellationToken_"></a>

### ScreensAsync(OperationContext, CancellationToken)


```csharp
public Task<IReadOnlyList<EngineScreen>> ScreensAsync(OperationContext context, CancellationToken cancellationToken)
```


The open screens of the session, the first one at the front ([List](/api/E2E.Engine/EngineScreensSpec/#E2E_Engine_EngineScreensSpec_List)). Only an engine whose
[AddressesScreens](/api/E2E.Engine/IEngine/#E2E_Engine_IEngine_AddressesScreens) is true implements it; the default refuses with `UNSUPPORTED_CAPABILITY` (.NET-only).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `context` | [OperationContext](/api/E2E.Engine/OperationContext/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;IReadOnlyList&lt;EngineScreen&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Electron_ElectronSession_ScreenshotArtifactAsync_"></a>
<a id="E2E_Electron_ElectronSession_ScreenshotArtifactAsync_System_String_E2E_Engine_EngineScreenshotOptions_E2E_Engine_OperationContext_System_Threading_CancellationToken_"></a>

### ScreenshotArtifactAsync(string?, EngineScreenshotOptions, OperationContext, CancellationToken)


```csharp
public Task<string> ScreenshotArtifactAsync(string? label, EngineScreenshotOptions options, OperationContext context, CancellationToken cancellationToken)
```


`ScreenshotArtifactAsync` of the whole page, cut to the clip when there is one:
upstream's `artifacts.screenshot` with `options`. Only an engine that declares [FullPageScreenshots](/api/E2E.Engine/IEngine/#E2E_Engine_IEngine_FullPageScreenshots) receives it.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `label` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `options` | [EngineScreenshotOptions](/api/E2E.Engine/EngineScreenshotOptions/) |  |
| `context` | [OperationContext](/api/E2E.Engine/OperationContext/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Electron_ElectronSession_ScreenshotArtifactAsync_System_String_E2E_Engine_OperationContext_System_Threading_CancellationToken_"></a>

### ScreenshotArtifactAsync(string?, OperationContext, CancellationToken)


```csharp
public Task<string> ScreenshotArtifactAsync(string? label, OperationContext context, CancellationToken cancellationToken)
```


`ScreenshotArtifactAsync` with `context`: upstream's `artifacts.screenshot`. The default drops the context (.NET-only).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `label` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `context` | [OperationContext](/api/E2E.Engine/OperationContext/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Electron_ElectronSession_ScreenshotArtifactAsync_System_String_System_Threading_CancellationToken_"></a>

### ScreenshotArtifactAsync(string?, CancellationToken)


```csharp
public Task<string> ScreenshotArtifactAsync(string? label, CancellationToken cancellationToken)
```


Captures a redacted screenshot into the attempt's artifact directory and returns its artifact-relative path, `screenshots/NNN-label.png`.
Every secure field is covered before the file is written. Upstream's `session.artifacts.screenshot`; an engine that keeps none
fails with `UNSUPPORTED_CAPABILITY`, as upstream's guard does.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `label` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Electron_ElectronSession_ScreenshotArtifactAsync_System_String_System_TimeSpan_E2E_Engine_OperationContext_System_Threading_CancellationToken_"></a>

### ScreenshotArtifactAsync(string?, TimeSpan, OperationContext, CancellationToken)


```csharp
public Task<string> ScreenshotArtifactAsync(string? label, TimeSpan timeout, OperationContext context, CancellationToken cancellationToken)
```


`ScreenshotArtifactAsync` with `context`: upstream's `artifacts.screenshot`. The default passes the timeout on as the context's timeout (.NET-only).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `label` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `timeout` | [TimeSpan](https://learn.microsoft.com/dotnet/api/system.timespan) |  |
| `context` | [OperationContext](/api/E2E.Engine/OperationContext/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Electron_ElectronSession_ScreenshotArtifactAsync_System_String_System_TimeSpan_System_Threading_CancellationToken_"></a>

### ScreenshotArtifactAsync(string?, TimeSpan, CancellationToken)


```csharp
public Task<string> ScreenshotArtifactAsync(string? label, TimeSpan timeout, CancellationToken cancellationToken)
```


`ScreenshotArtifactAsync` within `timeout`, the operation budget its snapshot
and capture share (upstream's `artifacts.screenshot`). The default passes it on as the call's timeout (.NET-only, as
`ObserveAsync`).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `label` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `timeout` | [TimeSpan](https://learn.microsoft.com/dotnet/api/system.timespan) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Electron_ElectronSession_ScreenshotAsync_"></a>
<a id="E2E_Electron_ElectronSession_ScreenshotAsync_E2E_Engine_OperationContext_System_Threading_CancellationToken_"></a>

### ScreenshotAsync(OperationContext, CancellationToken)


```csharp
public Task<EngineScreenshot> ScreenshotAsync(OperationContext context, CancellationToken cancellationToken)
```


[ScreenshotAsync(CancellationToken)](/api/E2E.Engine/IEngineSession/#E2E_Engine_IEngineSession_ScreenshotAsync_System_Threading_CancellationToken_) with `context`: upstream's `artifacts.screenshot`. The default drops the context (.NET-only).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `context` | [OperationContext](/api/E2E.Engine/OperationContext/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;EngineScreenshot&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Electron_ElectronSession_ScreenshotAsync_System_Threading_CancellationToken_"></a>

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

<a id="E2E_Electron_ElectronSession_ScreenshotAsync_System_TimeSpan_E2E_Engine_OperationContext_System_Threading_CancellationToken_"></a>

### ScreenshotAsync(TimeSpan, OperationContext, CancellationToken)


```csharp
public Task<EngineScreenshot> ScreenshotAsync(TimeSpan timeout, OperationContext context, CancellationToken cancellationToken)
```


`ScreenshotAsync` with `context`: upstream's `artifacts.screenshot` with its `operation.timeoutMs`. The default passes the timeout on as the context's timeout (.NET-only).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `timeout` | [TimeSpan](https://learn.microsoft.com/dotnet/api/system.timespan) |  |
| `context` | [OperationContext](/api/E2E.Engine/OperationContext/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;EngineScreenshot&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Electron_ElectronSession_ScreenshotAsync_System_TimeSpan_System_Threading_CancellationToken_"></a>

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

<a id="E2E_Electron_ElectronSession_SettleAttemptAsync_"></a>
<a id="E2E_Electron_ElectronSession_SettleAttemptAsync_System_TimeSpan_E2E_Engine_OperationContext_System_Threading_CancellationToken_"></a>

### SettleAttemptAsync(TimeSpan, OperationContext, CancellationToken)


```csharp
public Task SettleAttemptAsync(TimeSpan timeout, OperationContext context, CancellationToken cancellationToken)
```


`SettleAttemptAsync` with `context`: upstream's `settle(operation)`, whose `operation.timeoutMs` is the cleanup budget. The default drops the context (.NET-only).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `timeout` | [TimeSpan](https://learn.microsoft.com/dotnet/api/system.timespan) |  |
| `context` | [OperationContext](/api/E2E.Engine/OperationContext/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_ElectronSession_SettleAttemptAsync_System_TimeSpan_System_Threading_CancellationToken_"></a>

### SettleAttemptAsync(TimeSpan, CancellationToken)


```csharp
public Task SettleAttemptAsync(TimeSpan timeout, CancellationToken cancellationToken)
```


After the body has settled, and again after teardown, before the verdict, within the cleanup budget: report a failure that landed
on a path no step awaited (a callback the session ran for the test: a request interceptor, a native dialog handler). Wait for one
still running, then throw its error; the attempt fails with it the way a step would, an error already classified keeping its code.
MUST report each failure once. Upstream's `settleAttempt`, whose `EngineCleanupContext` is the timeout and the token.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `timeout` | [TimeSpan](https://learn.microsoft.com/dotnet/api/system.timespan) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_ElectronSession_StartVideoAsync_"></a>
<a id="E2E_Electron_ElectronSession_StartVideoAsync_E2E_Engine_OperationContext_System_Threading_CancellationToken_"></a>

### StartVideoAsync(OperationContext, CancellationToken)


```csharp
public Task StartVideoAsync(OperationContext context, CancellationToken cancellationToken)
```


[StartVideoAsync(CancellationToken)](/api/E2E.Engine/IEngineSession/#E2E_Engine_IEngineSession_StartVideoAsync_System_Threading_CancellationToken_) with `context`: upstream's `artifacts.startVideo`. The default drops the context (.NET-only).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `context` | [OperationContext](/api/E2E.Engine/OperationContext/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_ElectronSession_StartVideoAsync_System_Threading_CancellationToken_"></a>

### StartVideoAsync(CancellationToken)


```csharp
public Task StartVideoAsync(CancellationToken cancellationToken)
```


Starts recording the surface, once its page can be recorded. Engines that declare
[Video](/api/E2E.Engine/EngineCapabilities/#E2E_Engine_EngineCapabilities_Video) implement it. An attempt may start and stop more than once, never overlapping: the
runner calls it for the attempt's video and for each `app.StartRecordingAsync()`, and moves the files a stop returns
before the next start. Upstream's `startVideo`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_ElectronSession_StopVideoAsync_"></a>
<a id="E2E_Electron_ElectronSession_StopVideoAsync_E2E_Engine_OperationContext_System_Threading_CancellationToken_"></a>

### StopVideoAsync(OperationContext, CancellationToken)


```csharp
public Task<IReadOnlyList<VideoSegment>> StopVideoAsync(OperationContext context, CancellationToken cancellationToken)
```


[StopVideoAsync(CancellationToken)](/api/E2E.Engine/IEngineSession/#E2E_Engine_IEngineSession_StopVideoAsync_System_Threading_CancellationToken_) with `context`: upstream's `artifacts.stopVideo`. The default drops the context (.NET-only).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `context` | [OperationContext](/api/E2E.Engine/OperationContext/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;IReadOnlyList&lt;VideoSegment&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Electron_ElectronSession_StopVideoAsync_System_Threading_CancellationToken_"></a>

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

<a id="E2E_Electron_ElectronSession_SwipeAsync_"></a>
<a id="E2E_Electron_ElectronSession_SwipeAsync_E2E_Engine_ScrollDirection_System_Nullable_E2E_Engine_Momentum__E2E_Engine_OperationContext_System_Threading_CancellationToken_"></a>

### SwipeAsync(ScrollDirection, Momentum?, OperationContext, CancellationToken)


```csharp
public Task SwipeAsync(ScrollDirection direction, Momentum? momentum, OperationContext context, CancellationToken cancellationToken)
```


The window's swipe: upstream swipes the window root through `perform(root, swipe, operation)`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `direction` | [ScrollDirection](/api/E2E.Engine/ScrollDirection/) |  |
| `momentum` | `Momentum?` |  |
| `context` | [OperationContext](/api/E2E.Engine/OperationContext/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_ElectronSession_SwipeAsync_E2E_Engine_ScrollDirection_System_Nullable_E2E_Engine_Momentum__System_Threading_CancellationToken_"></a>

### SwipeAsync(ScrollDirection, Momentum?, CancellationToken)


```csharp
public Task SwipeAsync(ScrollDirection direction, Momentum? momentum, CancellationToken cancellationToken)
```


`SwipeAsync` with the stride of the gesture: upstream's `swipe(direction,
momentum)`. An engine that takes a momentum overrides it; the default drops it, so an engine with one stride swipes by that.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `direction` | [ScrollDirection](/api/E2E.Engine/ScrollDirection/) |  |
| `momentum` | `Momentum?` |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_ElectronSession_SwipeAsync_E2E_Engine_ScrollDirection_System_Threading_CancellationToken_"></a>

### SwipeAsync(ScrollDirection, CancellationToken)


```csharp
public Task SwipeAsync(ScrollDirection direction, CancellationToken cancellationToken)
```


Scrolls the viewport about three quarters of a screen. Engines that declare
[Scroll](/api/E2E.Engine/EngineCapabilities/#E2E_Engine_EngineCapabilities_Scroll) implement it.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `direction` | [ScrollDirection](/api/E2E.Engine/ScrollDirection/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_ElectronSession_SwitchTabAsync_"></a>
<a id="E2E_Electron_ElectronSession_SwitchTabAsync_System_Int32_E2E_Engine_OperationContext_System_Threading_CancellationToken_"></a>

### SwitchTabAsync(int, OperationContext, CancellationToken)


```csharp
public Task SwitchTabAsync(int index, OperationContext context, CancellationToken cancellationToken)
```


Shows the open tab at `index`, zero-based in the order the tabs opened, as [Tabs](/api/E2E.Engine/Observation/#E2E_Engine_Observation_Tabs) counts them:
every observation and action after it reads and acts on that tab. An index with no open tab is an `ACTION_FAILED` the model
reads. Engines that declare [SwitchTab](/api/E2E.Engine/EngineCapabilities/#E2E_Engine_EngineCapabilities_SwitchTab) implement it. Upstream's `session.switchTab`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `index` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |
| `context` | [OperationContext](/api/E2E.Engine/OperationContext/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_ElectronSession_TypeTextAsync_"></a>
<a id="E2E_Electron_ElectronSession_TypeTextAsync_System_String_System_Boolean_E2E_Engine_OperationContext_System_Threading_CancellationToken_"></a>

### TypeTextAsync(string, bool, OperationContext, CancellationToken)


```csharp
public Task TypeTextAsync(string text, bool replace, OperationContext context, CancellationToken cancellationToken)
```


`TypeTextAsync` with `context`: upstream's `keyboard.type`. The default drops the context (.NET-only).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `text` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `replace` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) |  |
| `context` | [OperationContext](/api/E2E.Engine/OperationContext/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_ElectronSession_TypeTextAsync_System_String_System_Boolean_System_Threading_CancellationToken_"></a>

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

<a id="E2E_Electron_ElectronSession_ViewportIntersectionAsync_"></a>
<a id="E2E_Electron_ElectronSession_ViewportIntersectionAsync_E2E_Engine_SemanticNode_E2E_Engine_OperationContext_System_Threading_CancellationToken_"></a>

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
