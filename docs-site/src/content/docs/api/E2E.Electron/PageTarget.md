---
title: "PageTarget"
description: "One page target of the app: a window's or a view's web contents, its DevTools session, the isolated world the engine's page-side code runs in, and its keyboa..."
editUrl: false
prev: false
next: false
sidebar:
  label: "PageTarget"
  hidden: true
---

<a id="E2E_Electron_PageTarget"></a>

Namespace: [E2E.Electron](/api/E2E.Electron/)


```csharp
public sealed class PageTarget : IInputTarget
```


One page target of the app: a window's or a view's web contents, its DevTools session, the isolated world the engine's page-side code
runs in, and its keyboard, mouse, and touchscreen. Port of upstream's `page.ts`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IInputTarget](/api/E2E.Engine.Cdp/IInputTarget/)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/Page.cs)

## Constructors

<a id="E2E_Electron_PageTarget__ctor_"></a>
<a id="E2E_Electron_PageTarget__ctor_System_String_E2E_Engine_Cdp_Session_System_String_E2E_Electron_PageTarget_E2E_Engine_Cdp_HeldInput_System_Boolean_"></a>

### PageTarget(string, Session, string, PageTarget?, HeldInput?, bool)


```csharp
public PageTarget(string targetId, Session session, string url, PageTarget? opener = null, HeldInput? held = null, bool emulatesTouch = false)
```


Creates the page of `targetId`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `targetId` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The DevTools target id. |
| `session` | [Session](/api/E2E.Engine.Cdp/Session/) | The target's session. |
| `url` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The page's address. |
| `opener` | [PageTarget](./) | The window whose page opened this one with `window.open` or a link, when one did. |
| `held` | [HeldInput](/api/E2E.Engine.Cdp/HeldInput/) | What is held down, shared across the app's pages. Default: the opener's, else a new one. |
| `emulatesTouch` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) | Whether this target emulates a touchscreen (`electron({ touchscreen: true })`). |

## Fields

<a id="E2E_Electron_PageTarget_MaxTimerMs"></a>

### MaxTimerMs


```csharp
public const long MaxTimerMs = 2147483647
```


The largest timer a timeout can ask for, in milliseconds (upstream's `MAX_TIMER_MS`).

**Value:** [long](https://learn.microsoft.com/dotnet/api/system.int64)

<a id="E2E_Electron_PageTarget_WorldName"></a>

### WorldName


```csharp
public const string WorldName = "__e2e_electron__"
```


The isolated world the engine's own page-side reads run in, apart from the app's globals. Upstream's `WORLD_NAME`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

## Properties

<a id="E2E_Electron_PageTarget_ChildFrameNavigations_"></a>
<a id="E2E_Electron_PageTarget_ChildFrameNavigations"></a>

### ChildFrameNavigations


```csharp
public int ChildFrameNavigations { get; }
```


How many times a frame inside the page navigated, to another document or within its own.

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Electron_PageTarget_DocumentNavigations_"></a>
<a id="E2E_Electron_PageTarget_DocumentNavigations"></a>

### DocumentNavigations


```csharp
public int DocumentNavigations { get; }
```


How many times the page's main frame went to another document: a window that closes tears its document down without one. Upstream's `documentNavigations`.

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Electron_PageTarget_EmulatesTouch_"></a>
<a id="E2E_Electron_PageTarget_EmulatesTouch"></a>

### EmulatesTouch


```csharp
public bool EmulatesTouch { get; }
```


Whether this target emulates a touchscreen (`electron({ touchscreen: true })`). Upstream's `emulatesTouch`.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Electron_PageTarget_Generation_"></a>
<a id="E2E_Electron_PageTarget_Generation"></a>

### Generation


```csharp
public int Generation { get; }
```


A node id carries this generation to reject nodes of an old document. Both context teardown and frame navigation can advance it
in one load.

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Electron_PageTarget_HasLoaded_"></a>
<a id="E2E_Electron_PageTarget_HasLoaded"></a>

### HasLoaded


```csharp
public bool HasLoaded { get; }
```


Whether the current document has fired its load event.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Electron_PageTarget_Held_"></a>
<a id="E2E_Electron_PageTarget_Held"></a>

### Held


```csharp
public HeldInput Held { get; }
```


What is held down, shared across the app's pages.

**Value:** [HeldInput](/api/E2E.Engine.Cdp/HeldInput/)

<a id="E2E_Electron_PageTarget_Keyboard_"></a>
<a id="E2E_Electron_PageTarget_Keyboard"></a>

### Keyboard


```csharp
public Keyboard Keyboard { get; }
```


The page's keyboard.

**Value:** [Keyboard](/api/E2E.Engine.Cdp/Keyboard/)

<a id="E2E_Electron_PageTarget_Mouse_"></a>
<a id="E2E_Electron_PageTarget_Mouse"></a>

### Mouse


```csharp
public Mouse Mouse { get; }
```


The page's mouse.

**Value:** [Mouse](/api/E2E.Engine.Cdp/Mouse/)

<a id="E2E_Electron_PageTarget_Opener_"></a>
<a id="E2E_Electron_PageTarget_Opener"></a>

### Opener


```csharp
public PageTarget? Opener { get; }
```


The window whose page opened this one with `window.open` or a link, when one did.

**Value:** [PageTarget](./)

<a id="E2E_Electron_PageTarget_SameDocumentNavigations_"></a>
<a id="E2E_Electron_PageTarget_SameDocumentNavigations"></a>

### SameDocumentNavigations


```csharp
public int SameDocumentNavigations { get; }
```


How many times the page went to another history entry of the same document (a fragment, pushState, back to one).

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_Electron_PageTarget_Session_"></a>
<a id="E2E_Electron_PageTarget_Session"></a>

### Session


```csharp
public Session Session { get; }
```


The session of the page's target.

**Value:** [Session](/api/E2E.Engine.Cdp/Session/)

<a id="E2E_Electron_PageTarget_TargetId_"></a>
<a id="E2E_Electron_PageTarget_TargetId"></a>

### TargetId


```csharp
public string TargetId { get; }
```


The DevTools target id.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_PageTarget_TouchEmulationError_"></a>
<a id="E2E_Electron_PageTarget_TouchEmulationError"></a>

### TouchEmulationError


```csharp
public EngineException? TouchEmulationError { get; }
```


Failure recorded if touchscreen emulation could not be enabled or restored on this live page. Upstream's `touchEmulationError`.

**Value:** [EngineException](/api/E2E/EngineException/)

<a id="E2E_Electron_PageTarget_Touchscreen_"></a>
<a id="E2E_Electron_PageTarget_Touchscreen"></a>

### Touchscreen


```csharp
public Touchscreen Touchscreen { get; }
```


The page's touchscreen. Upstream's `touchscreen`.

**Value:** [Touchscreen](/api/E2E.Engine.Cdp/Touchscreen/)

<a id="E2E_Electron_PageTarget_UnreachableUrl_"></a>
<a id="E2E_Electron_PageTarget_UnreachableUrl"></a>

### UnreachableUrl


```csharp
public string? UnreachableUrl { get; }
```


The address the current document stands in for, when it did not load. Upstream's `unreachableUrl`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

## Methods

<a id="E2E_Electron_PageTarget_BringToFrontAsync_"></a>
<a id="E2E_Electron_PageTarget_BringToFrontAsync"></a>

### BringToFrontAsync()


```csharp
public Task BringToFrontAsync()
```


Brings the page's window to the front. Upstream's `bringToFront`.

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_PageTarget_CapturedAsync_"></a>
<a id="E2E_Electron_PageTarget_CapturedAsync__1_System_Func_System_Threading_Tasks_Task___0___"></a>

### `CapturedAsync<T>(Func<Task<T>>)`


```csharp
public Task<T> CapturedAsync<T>(Func<Task<T>> capture)
```


A hidden window may never answer a screenshot request unless something captures it. Chromium draws nothing of a window that is
hidden or minimized, and a screencast is the protocol's way to say so. Upstream's `captured`.

**Type parameters**

| Name | Description |
| --- | --- |
| `T` |  |

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `capture` | [Func&lt;Task&lt;T&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-1) |  |

**Returns:** [Task&lt;T&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Electron_PageTarget_ClosedAloneAsync_"></a>
<a id="E2E_Electron_PageTarget_ClosedAloneAsync"></a>

### ClosedAloneAsync()


```csharp
public Task<bool> ClosedAloneAsync()
```


Whether the window closed while its app stays open: the browser destroyed the page's own target, and the app is not quitting. Upstream's `closedAlone`.

**Returns:** [Task&lt;bool&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Electron_PageTarget_Crashed_"></a>
<a id="E2E_Electron_PageTarget_Crashed"></a>

### Crashed()


```csharp
public void Crashed()
```


The renderer crashed: its document is gone, and so is every answer it owed. A gesture still waiting for one would hold the next
back for good, and nothing it pressed is held in the renderer that comes next. Upstream's `crashed`.

<a id="E2E_Electron_PageTarget_CurrentWorld_"></a>
<a id="E2E_Electron_PageTarget_CurrentWorld"></a>

### CurrentWorld()


```csharp
public Task<int>? CurrentWorld()
```


The execution context of the current document's isolated world if it has already been created. Upstream's `currentWorld`.

**Returns:** [Task&lt;int&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Electron_PageTarget_Destroyed_"></a>
<a id="E2E_Electron_PageTarget_Destroyed_System_Func_System_Threading_Tasks_Task_System_Boolean___"></a>

### `Destroyed(Func<Task<bool>>)`


```csharp
public void Destroyed(Func<Task<bool>> staysOpen)
```


The browser destroyed the page's own target, as it does when the window closes and when the app quits: `staysOpen`
tells the two apart. A connection that drops closes the page without this. Upstream's `destroyed`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `staysOpen` | [Func&lt;Task&lt;bool&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-1) |  |

<a id="E2E_Electron_PageTarget_DocumentChanged_"></a>
<a id="E2E_Electron_PageTarget_DocumentChanged"></a>

### DocumentChanged()


```csharp
public void DocumentChanged()
```


The page has another document: the isolated world of the last one is dropped, and its nodes are no longer this page's. Neither are
its frames of other sites, so a frame's refusal to emulate a touchscreen goes too. A refusal on the window's own session stays: a
new document does not emulate a touchscreen the window refused. Upstream's `documentChanged`.

<a id="E2E_Electron_PageTarget_Emit_"></a>
<a id="E2E_Electron_PageTarget_Emit_E2E_Electron_PageEvent_"></a>

### Emit(PageEvent)


```csharp
public void Emit(PageEvent pageEvent)
```


Tells the page's handlers of `pageEvent`. Upstream's `emit`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `pageEvent` | [PageEvent](/api/E2E.Electron/PageEvent/) |  |

<a id="E2E_Electron_PageTarget_EnsureBindingAsync_"></a>
<a id="E2E_Electron_PageTarget_EnsureBindingAsync_System_String_"></a>

### EnsureBindingAsync(string)


```csharp
public Task EnsureBindingAsync(string name)
```


Registers a DevTools runtime binding in the engine's isolated world once per session. Upstream's `ensureBinding`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `name` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_PageTarget_EvaluateAsync_"></a>
<a id="E2E_Electron_PageTarget_EvaluateAsync__1_System_String_System_Object___"></a>

### `EvaluateAsync<T>(string, params object?[])`


```csharp
public Task<T?> EvaluateAsync<T>(string function, params object?[] args)
```


Calls a self-contained page function (`function`, a function expression's source) in the isolated world with
JSON arguments and returns its JSON result. Upstream's `evaluate`.

**Type parameters**

| Name | Description |
| --- | --- |
| `T` |  |

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `function` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `args` | [object\[\]](https://learn.microsoft.com/dotnet/api/system.object) |  |

**Returns:** [Task&lt;T&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Electron_PageTarget_EvaluateInPageAsync_"></a>
<a id="E2E_Electron_PageTarget_EvaluateInPageAsync_System_String_System_Object_"></a>

### EvaluateInPageAsync(string, object?)


```csharp
public Task<object?> EvaluateInPageAsync(string source, object? arg)
```


Runs test code in the page's own world, where the app's globals are: `source` is a function expression called
with `arg`. Throws [EvaluateException](/api/E2E.Electron/EvaluateException/) when the code throws. Upstream's `evaluateInPage`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `source` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `arg` | [object](https://learn.microsoft.com/dotnet/api/system.object) |  |

**Returns:** [Task&lt;object&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Electron_PageTarget_ExclusiveAsync_"></a>
<a id="E2E_Electron_PageTarget_ExclusiveAsync_System_Func_System_Threading_Tasks_Task__E2E_Internal_Deadline_System_TimeProvider_"></a>

### `ExclusiveAsync(Func<Task>, Deadline, TimeProvider?)`


```csharp
public Task ExclusiveAsync(Func<Task> gesture, Deadline deadline, TimeProvider? clock = null)
```


Runs one gesture after the ones before it have let go. A gesture its caller stopped waiting for still has keys and buttons to
release once the page answers; the next one starts with none held. One that never lets go (a page that stopped drawing frames
answers no wait for one) holds its turn only a moment past `deadline`, its operation's end. Its turn starts when
the one before it ends, however long it waited. Upstream's `exclusive`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `gesture` | [Func&lt;Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-1) |  |
| `deadline` | [Deadline](/api/E2E.Internal/Deadline/) |  |
| `clock` | [TimeProvider](https://learn.microsoft.com/dotnet/api/system.timeprovider) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_PageTarget_ExclusiveAsync__1_System_Func_System_Threading_Tasks_Task___0___E2E_Internal_Deadline_System_TimeProvider_"></a>

### `ExclusiveAsync<T>(Func<Task<T>>, Deadline, TimeProvider?)`


```csharp
public Task<T> ExclusiveAsync<T>(Func<Task<T>> gesture, Deadline deadline, TimeProvider? clock = null)
```


Runs one gesture after the ones before it have let go. A gesture its caller stopped waiting for still has keys and buttons to
release once the page answers; the next one starts with none held. One that never lets go (a page that stopped drawing frames
answers no wait for one) holds its turn only a moment past `deadline`, its operation's end. Its turn starts when
the one before it ends, however long it waited. Upstream's `exclusive`.

**Type parameters**

| Name | Description |
| --- | --- |
| `T` |  |

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `gesture` | [Func&lt;Task&lt;T&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-1) |  |
| `deadline` | [Deadline](/api/E2E.Internal/Deadline/) |  |
| `clock` | [TimeProvider](https://learn.microsoft.com/dotnet/api/system.timeprovider) |  |

**Returns:** [Task&lt;T&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Electron_PageTarget_FailTouchEmulation_"></a>
<a id="E2E_Electron_PageTarget_FailTouchEmulation_E2E_Electron_TouchEmulationScope_E2E_EngineException_"></a>

### FailTouchEmulation(TouchEmulationScope, EngineException)


```csharp
public void FailTouchEmulation(TouchEmulationScope scope, EngineException error)
```


Marks this page as failed for touchscreen emulation so subsequent steps fail closed instead of running half-emulated. Upstream's `failTouchEmulation`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `scope` | [TouchEmulationScope](/api/E2E.Electron/TouchEmulationScope/) |  |
| `error` | [EngineException](/api/E2E/EngineException/) |  |

<a id="E2E_Electron_PageTarget_FocusKeyboardWith_"></a>
<a id="E2E_Electron_PageTarget_FocusKeyboardWith_System_Func_System_Action_System_Threading_Tasks_Task__"></a>

### `FocusKeyboardWith(Func<Action, Task>?)`


```csharp
public void FocusKeyboardWith(Func<Action, Task>? focus)
```


What gives this page the keyboard, for one whose keys go through another page's element (a `<webview>` guest); null for
one that takes them itself. It calls `focus`'s argument to check the call still runs. Upstream's `focusKeyboardWith`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `focus` | [Func&lt;Action, Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-2) |  |

<a id="E2E_Electron_PageTarget_IsClosed_"></a>
<a id="E2E_Electron_PageTarget_IsClosed"></a>

### IsClosed()


```csharp
public bool IsClosed()
```


Whether the page closed. Upstream's `isClosed`.

**Returns:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Electron_PageTarget_IsCrashed_"></a>
<a id="E2E_Electron_PageTarget_IsCrashed"></a>

### IsCrashed()


```csharp
public bool IsCrashed()
```


Whether the page's renderer crashed. Upstream's `isCrashed`.

**Returns:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Electron_PageTarget_IsGuest_"></a>
<a id="E2E_Electron_PageTarget_IsGuest"></a>

### IsGuest()


```csharp
public bool IsGuest()
```


Whether the page is a `<webview>` guest of another page. Upstream's `isGuest`.

**Returns:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Electron_PageTarget_KeepDrawing_"></a>
<a id="E2E_Electron_PageTarget_KeepDrawing"></a>

### KeepDrawing()


```csharp
public Action KeepDrawing()
```


Keeps frames flowing until the last screenshot or gesture releases the window. Upstream's `keepDrawing`.

**Returns:** [Action](https://learn.microsoft.com/dotnet/api/system.action)

<a id="E2E_Electron_PageTarget_LoadFailure_"></a>
<a id="E2E_Electron_PageTarget_LoadFailure"></a>

### LoadFailure()


```csharp
public TestException? LoadFailure()
```


Why the current document is an error page, when the address it was to show did not load. Upstream's `loadFailure`.

**Returns:** [TestException](/api/E2E/TestException/)

<a id="E2E_Electron_PageTarget_MarkLoaded_"></a>
<a id="E2E_Electron_PageTarget_MarkLoaded"></a>

### MarkLoaded()


```csharp
public void MarkLoaded()
```


The current document fired its load event. Upstream's `markLoaded`.

<a id="E2E_Electron_PageTarget_Navigated_"></a>
<a id="E2E_Electron_PageTarget_Navigated_System_String_"></a>

### Navigated(string)


```csharp
public void Navigated(string url)
```


The page went to `url`. Upstream's `navigated`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `url` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

<a id="E2E_Electron_PageTarget_NavigatedInChildFrame_"></a>
<a id="E2E_Electron_PageTarget_NavigatedInChildFrame"></a>

### NavigatedInChildFrame()


```csharp
public void NavigatedInChildFrame()
```


A frame inside the page navigated. Upstream's `navigatedInChildFrame`.

<a id="E2E_Electron_PageTarget_NavigatedToDocument_"></a>
<a id="E2E_Electron_PageTarget_NavigatedToDocument_System_String_"></a>

### NavigatedToDocument(string?)


```csharp
public void NavigatedToDocument(string? unreachableUrl = null)
```


The page's main frame went to another document. Upstream's `navigatedToDocument`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `unreachableUrl` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The address that did not load, when the document is the error page shown in its place. |

<a id="E2E_Electron_PageTarget_NavigatedWithinDocument_"></a>
<a id="E2E_Electron_PageTarget_NavigatedWithinDocument"></a>

### NavigatedWithinDocument()


```csharp
public void NavigatedWithinDocument()
```


The page went to another entry of its document. Upstream's `navigatedWithinDocument`.

<a id="E2E_Electron_PageTarget_NextAsync_"></a>
<a id="E2E_Electron_PageTarget_NextAsync_E2E_Electron_PageEvent_"></a>

### NextAsync(PageEvent)


```csharp
public Task NextAsync(PageEvent pageEvent)
```


Completes at the page's next `pageEvent`. Upstream's `next`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `pageEvent` | [PageEvent](/api/E2E.Electron/PageEvent/) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_PageTarget_On_"></a>
<a id="E2E_Electron_PageTarget_On_E2E_Electron_PageEvent_System_Action_"></a>

### On(PageEvent, Action)


```csharp
public IDisposable On(PageEvent pageEvent, Action handler)
```


Calls `handler` at each `pageEvent`; dispose the result to stop. Upstream's `on`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `pageEvent` | [PageEvent](/api/E2E.Electron/PageEvent/) |  |
| `handler` | [Action](https://learn.microsoft.com/dotnet/api/system.action) |  |

**Returns:** [IDisposable](https://learn.microsoft.com/dotnet/api/system.idisposable)

<a id="E2E_Electron_PageTarget_ReloadAsync_"></a>
<a id="E2E_Electron_PageTarget_ReloadAsync_E2E_Electron_Budget_System_Threading_CancellationToken_System_Func_System_Threading_Tasks_Task__"></a>

### `ReloadAsync(Budget, CancellationToken, Func<Task>?)`


```csharp
public Task ReloadAsync(Budget budget, CancellationToken signal = default, Func<Task>? send = null)
```


Reloads the page's document and completes once the new one has loaded: a load the document before it was still finishing does not
count. A reload refused while the page is committing a new document is sent again until `budget` runs out. A
renderer that crashed just before an accepted reload took it down is reloaded once more. Throws when the window closes, its renderer
crashes again or in the new document, or the document does not load. Upstream's `reload`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `budget` | [Budget](/api/E2E.Electron/Budget/) | The call's budget: it sends the command, and its mark is withdrawn when a send is refused. |
| `signal` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) | The call's cancellation. |
| `send` | [Func&lt;Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-1) | What reloads the page. Default: the `Page.reload` command. |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_PageTarget_ReserveIds_"></a>
<a id="E2E_Electron_PageTarget_ReserveIds_System_Int32_"></a>

### ReserveIds(int)


```csharp
public long ReserveIds(int count)
```


Reserves `count` ids for one read's new nodes and returns the first: a read that was abandoned never shares one with a later read. Upstream's `reserveIds`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `count` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |

**Returns:** [long](https://learn.microsoft.com/dotnet/api/system.int64)

<a id="E2E_Electron_PageTarget_RetryWhileCommittingAsync_"></a>
<a id="E2E_Electron_PageTarget_RetryWhileCommittingAsync__1_System_Func_System_Threading_Tasks_Task___0___E2E_Internal_Deadline_System_Threading_CancellationToken_System_Action_System_TimeProvider_"></a>

### `RetryWhileCommittingAsync<T>(Func<Task<T>>, Deadline, CancellationToken, Action?, TimeProvider?)`


```csharp
public static Task<T> RetryWhileCommittingAsync<T>(Func<Task<T>> send, Deadline deadline, CancellationToken signal = default, Action? onRefused = null, TimeProvider? clock = null)
```


Retries a CDP `Page.*` command across Chromium's brief RenderDocument commit gap (`-32000: Not attached to an active page`)
until it succeeds or `deadline` expires. Calls `onRefused` on a committing-page refusal so a caller
can withdraw an optimistic commit mark before waiting. Upstream's `retryWhileCommitting`.

**Type parameters**

| Name | Description |
| --- | --- |
| `T` |  |

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `send` | [Func&lt;Task&lt;T&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-1) | One attempt. |
| `deadline` | [Deadline](/api/E2E.Internal/Deadline/) | When the retries stop. |
| `signal` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) | Cuts the wait between attempts short. |
| `onRefused` | [Action](https://learn.microsoft.com/dotnet/api/system.action) | Called on each refusal, before the wait. |
| `clock` | [TimeProvider](https://learn.microsoft.com/dotnet/api/system.timeprovider) | .NET-only: the clock the deadline and the wait read. Default: the system's. |

**Returns:** [Task&lt;T&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Electron_PageTarget_ScriptAsync_"></a>
<a id="E2E_Electron_PageTarget_ScriptAsync_System_String_System_Nullable_System_Int32__"></a>

### ScriptAsync(string, int?)


```csharp
public Task<string> ScriptAsync(string source, int? contextId = null)
```


Keeps a function as a private DevTools handle until Chromium destroys its context. Only constant engine sources belong here, never
call data. A failed installation leaves the next read free to try again. Upstream's `script`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `source` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `contextId` | [int?](https://learn.microsoft.com/dotnet/api/system.int32) |  |

**Returns:** [Task&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Electron_PageTarget_SetRecording_"></a>
<a id="E2E_Electron_PageTarget_SetRecording_System_Boolean_"></a>

### SetRecording(bool)


```csharp
public void SetRecording(bool active)
```


Video owns the session's one screencast while it records, even if a gesture or screenshot is in progress. Upstream's
`setRecording`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `active` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) |  |

<a id="E2E_Electron_PageTarget_TakeKeyboardAsync_"></a>
<a id="E2E_Electron_PageTarget_TakeKeyboardAsync_System_Action_"></a>

### TakeKeyboardAsync(Action)


```csharp
public Task TakeKeyboardAsync(Action check)
```


Makes the page's keys reach it, before keyboard input. Upstream's `takeKeyboard`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `check` | [Action](https://learn.microsoft.com/dotnet/api/system.action) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_PageTarget_TargetNavigated_"></a>
<a id="E2E_Electron_PageTarget_TargetNavigated_System_String_"></a>

### TargetNavigated(string)


```csharp
public void TargetNavigated(string url)
```


The browser says the page's target is at `url`. For a page that did not load it names the address that failed, while the
document is the error page, whose address the page keeps. Upstream's `targetNavigated`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `url` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

<a id="E2E_Electron_PageTarget_Thrown_"></a>
<a id="E2E_Electron_PageTarget_Thrown_System_Text_Json_JsonElement_"></a>

### Thrown(JsonElement)


```csharp
public static string Thrown(JsonElement details)
```


What a page function threw, as the protocol reports it. Upstream's `thrown`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `details` | [JsonElement](https://learn.microsoft.com/dotnet/api/system.text.json.jsonelement) |  |

**Returns:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_PageTarget_TitleAsync_"></a>
<a id="E2E_Electron_PageTarget_TitleAsync"></a>

### TitleAsync()


```csharp
public Task<string> TitleAsync()
```


The document's title; empty while the page has no document to ask. Upstream's `title`.

**Returns:** [Task&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Electron_PageTarget_Typed_"></a>
<a id="E2E_Electron_PageTarget_Typed_System_String_"></a>

### Typed(string)


```csharp
public void Typed(string type)
```


The kind of target the browser says the page is. Upstream's `typed`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `type` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

<a id="E2E_Electron_PageTarget_Url_"></a>
<a id="E2E_Electron_PageTarget_Url"></a>

### Url()


```csharp
public string Url()
```


The page's address. Upstream's `url()`.

**Returns:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_PageTarget_WorldAsync_"></a>
<a id="E2E_Electron_PageTarget_WorldAsync"></a>

### WorldAsync()


```csharp
public Task<int> WorldAsync()
```


The execution context of the engine's isolated world in the page's main frame, made once per document. Upstream's `world`.

**Returns:** [Task&lt;int&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)
