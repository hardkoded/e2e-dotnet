---
title: "Windows"
description: "The running app's windows: the registry of the pages it opened, which one is shown (the one a call that names no window goes to, as the agent's do), which on..."
editUrl: false
prev: false
next: false
sidebar:
  label: "Windows"
  hidden: true
---

<a id="E2E_Electron_Windows"></a>

Namespace: [E2E.Electron](/api/E2E.Electron/)


```csharp
public sealed class Windows
```


The running app's windows: the registry of the pages it opened, which one is shown (the one a call that names no window goes to, as the agent's
do), which one is first (the one a test's `screen` stays on), and the node refs that name a node in one. Port of upstream's `windows.ts`. The registry is read by operations and written by page events from other threads, so
each member holds a lock; upstream runs on one thread.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

## Fields

<a id="E2E_Electron_Windows_RootId"></a>

### RootId


```csharp
public const string RootId = "window"
```


The observation root's id: one surface, one root, whichever window it reads. Upstream's `ROOT_ID`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

## Properties

<a id="E2E_Electron_Windows_OnShown_"></a>
<a id="E2E_Electron_Windows_OnShown"></a>

### OnShown


```csharp
public Action<AppWindow?>? OnShown { get; set; }
```


Told each time another window, or none, becomes the shown one.

**Value:** [Action&lt;AppWindow&gt;](https://learn.microsoft.com/dotnet/api/system.action-1)

## Methods

<a id="E2E_Electron_Windows_Activate_"></a>
<a id="E2E_Electron_Windows_Activate_E2E_Electron_AppWindow_"></a>

### Activate(AppWindow)


```csharp
public void Activate(AppWindow window)
```


Makes an open window the shown one.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `window` | [AppWindow](/api/E2E.Electron/AppWindow/) |  |

<a id="E2E_Electron_Windows_Add_"></a>
<a id="E2E_Electron_Windows_Add_E2E_Electron_PageTarget_"></a>

### Add(PageTarget)


```csharp
public AppWindow? Add(PageTarget page)
```


Registers a page the app opened, once; null when it is already known or closed. Its node ids get a serial of their own.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `page` | [PageTarget](/api/E2E.Electron/PageTarget/) |  |

**Returns:** [AppWindow](/api/E2E.Electron/AppWindow/)

<a id="E2E_Electron_Windows_Attach_"></a>
<a id="E2E_Electron_Windows_Attach_E2E_Electron_PageTarget_"></a>

### Attach(PageTarget)


```csharp
public void Attach(PageTarget page)
```


A page attached, before it answers as a window: one that opened while another window was open never takes the first screen's place,
even when that window closes before this one is added. Upstream's `attach`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `page` | [PageTarget](/api/E2E.Electron/PageTarget/) |  |

<a id="E2E_Electron_Windows_Bind_"></a>
<a id="E2E_Electron_Windows_Bind_E2E_Engine_NodeRef_System_String_"></a>

### Bind(NodeRef, string?)


```csharp
public (AppWindow Window, string Node) Bind(NodeRef nodeRef, string? screen = null)
```


The window and the node id (the one the reader stamped, `e` and a number) a ref names, in the window `screen` names or else the shown one; a stale error when the node is gone
or from another window, and `ACTION_FAILED` when the window the call names has closed.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `nodeRef` | [NodeRef](/api/E2E.Engine/NodeRef/) |  |
| `screen` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** `(AppWindow Window, string Node)`

<a id="E2E_Electron_Windows_Clear_"></a>
<a id="E2E_Electron_Windows_Clear"></a>

### Clear()


```csharp
public void Clear()
```


Forgets every window: the app quit. The first one's serial is kept, so what it logs as it closes still names it, until a launch replaces it.

<a id="E2E_Electron_Windows_Closable_"></a>
<a id="E2E_Electron_Windows_Closable_System_Int32_"></a>

### Closable(int)


```csharp
public AppWindow Closable(int index)
```


The open window at `index`, which closing leaves another open.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `index` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |

**Returns:** [AppWindow](/api/E2E.Electron/AppWindow/)

<a id="E2E_Electron_Windows_ClosedScreen_"></a>
<a id="E2E_Electron_Windows_ClosedScreen_System_String_"></a>

### ClosedScreen(string)


```csharp
public static TestException ClosedScreen(string screen)
```


The failure of a call that names a window no longer open: never a read of another window in its place. Upstream's `closedScreen`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `screen` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [TestException](/api/E2E/TestException/)

<a id="E2E_Electron_Windows_Current_"></a>
<a id="E2E_Electron_Windows_Current"></a>

### Current()


```csharp
public AppWindow? Current()
```


The shown window, which the agent and the app's members read: the one chosen, else the first the app opened. Once that one closes, the window that
opened it, else the one shown before it that is still open, else the newest.

**Returns:** [AppWindow](/api/E2E.Electron/AppWindow/)

<a id="E2E_Electron_Windows_Discard_"></a>
<a id="E2E_Electron_Windows_Discard_E2E_Electron_PageTarget_"></a>

### Discard(PageTarget)


```csharp
public void Discard(PageTarget page)
```


Forgets a window that closed. A read can fail on a closed window before its close event arrives; it discards the window itself and
reads again.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `page` | [PageTarget](/api/E2E.Electron/PageTarget/) |  |

<a id="E2E_Electron_Windows_First_"></a>
<a id="E2E_Electron_Windows_First"></a>

### First()


```csharp
public AppWindow? First()
```


The window [FirstScreen](/api/E2E.Engine/OperationContext/#E2E_Engine_OperationContext_FirstScreen) names, while it is open. Upstream's `first`.

**Returns:** [AppWindow](/api/E2E.Electron/AppWindow/)

<a id="E2E_Electron_Windows_Has_"></a>
<a id="E2E_Electron_Windows_Has_E2E_Electron_PageTarget_"></a>

### Has(PageTarget)


```csharp
public bool Has(PageTarget page)
```


Whether a page is registered as a window.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `page` | [PageTarget](/api/E2E.Electron/PageTarget/) |  |

**Returns:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Electron_Windows_Includes_"></a>
<a id="E2E_Electron_Windows_Includes_E2E_Electron_AppWindow_"></a>

### Includes(AppWindow)


```csharp
public bool Includes(AppWindow window)
```


Whether `window` is one of the open windows. Upstream's `includes`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `window` | [AppWindow](/api/E2E.Electron/AppWindow/) |  |

**Returns:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Electron_Windows_IsCrashed_"></a>
<a id="E2E_Electron_Windows_IsCrashed_E2E_Electron_AppWindow_"></a>

### IsCrashed(AppWindow)


```csharp
public bool IsCrashed(AppWindow window)
```


Whether the window's renderer crashed and has not loaded a page since.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `window` | [AppWindow](/api/E2E.Electron/AppWindow/) |  |

**Returns:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Electron_Windows_IsFirst_"></a>
<a id="E2E_Electron_Windows_IsFirst_E2E_Electron_AppWindow_"></a>

### IsFirst(AppWindow)


```csharp
public bool IsFirst(AppWindow window)
```


Whether `window` is the one [FirstScreen](/api/E2E.Engine/OperationContext/#E2E_Engine_OperationContext_FirstScreen) names, open or closed. Upstream's `isFirst`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `window` | [AppWindow](/api/E2E.Electron/AppWindow/) |  |

**Returns:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Electron_Windows_IsShownPage_"></a>
<a id="E2E_Electron_Windows_IsShownPage_E2E_Electron_PageTarget_"></a>

### IsShownPage(PageTarget)


```csharp
public bool IsShownPage(PageTarget page)
```


Whether a page is the shown window's.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `page` | [PageTarget](/api/E2E.Electron/PageTarget/) |  |

**Returns:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Electron_Windows_LocatorOf_"></a>
<a id="E2E_Electron_Windows_LocatorOf_E2E_Engine_NodeRef_"></a>

### LocatorOf(NodeRef)


```csharp
public LocatorExpression? LocatorOf(NodeRef nodeRef)
```


The expression that last matched the node alone. Upstream's `locatorOf`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `nodeRef` | [NodeRef](/api/E2E.Engine/NodeRef/) |  |

**Returns:** [LocatorExpression](/api/E2E/LocatorExpression/)

<a id="E2E_Electron_Windows_MarkCrashed_"></a>
<a id="E2E_Electron_Windows_MarkCrashed_E2E_Electron_PageTarget_"></a>

### MarkCrashed(PageTarget)


```csharp
public void MarkCrashed(PageTarget page)
```


Marks a window whose renderer crashed, until it loads a page again.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `page` | [PageTarget](/api/E2E.Electron/PageTarget/) |  |

<a id="E2E_Electron_Windows_MarkLoaded_"></a>
<a id="E2E_Electron_Windows_MarkLoaded_E2E_Electron_PageTarget_"></a>

### MarkLoaded(PageTarget)


```csharp
public void MarkLoaded(PageTarget page)
```


Marks a window that loaded a page again.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `page` | [PageTarget](/api/E2E.Electron/PageTarget/) |  |

<a id="E2E_Electron_Windows_NodeId_"></a>
<a id="E2E_Electron_Windows_NodeId_E2E_Electron_AppWindow_System_Int32_System_String_"></a>

### NodeId(AppWindow, int, string)


```csharp
public static string NodeId(AppWindow window, int generation, string id)
```


The node id a window's node carries: the window's serial, which of its documents the node was read in, and the id the reader stamped on its
element. `generation` is the page's when the read began, not when the id is made: a navigation may have landed in between.
Upstream's `nodeId`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `window` | [AppWindow](/api/E2E.Electron/AppWindow/) |  |
| `generation` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |
| `id` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_Windows_Open_"></a>
<a id="E2E_Electron_Windows_Open"></a>

### Open()


```csharp
public IReadOnlyList<AppWindow> Open()
```


The open windows, in the order they were registered: each once it has a renderer, after it started loading its first page. A
`WebContentsView` is a page of its own and counts as a window.

**Returns:** [IReadOnlyList&lt;AppWindow&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Electron_Windows_RememberLocator_"></a>
<a id="E2E_Electron_Windows_RememberLocator_System_Collections_Generic_IReadOnlyList_E2E_Engine_NodeRef__E2E_LocatorExpression_"></a>

### `RememberLocator(IReadOnlyList<NodeRef>, LocatorExpression)`


```csharp
public void RememberLocator(IReadOnlyList<NodeRef> refs, LocatorExpression expression)
```


Keeps the expression that matched a node alone; a node it matched among others is forgotten. Upstream's `rememberLocator`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `refs` | [IReadOnlyList&lt;NodeRef&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1) |  |
| `expression` | [LocatorExpression](/api/E2E/LocatorExpression/) |  |

<a id="E2E_Electron_Windows_Require_"></a>
<a id="E2E_Electron_Windows_Require"></a>

### Require()


```csharp
public AppWindow Require()
```


The current window, or why there is none.

**Returns:** [AppWindow](/api/E2E.Electron/AppWindow/)

<a id="E2E_Electron_Windows_Resolve_"></a>
<a id="E2E_Electron_Windows_Resolve_System_String_"></a>

### Resolve(string?)


```csharp
public CallWindow Resolve(string? screen)
```


Where a call goes, by its [Screen](/api/E2E.Engine/OperationContext/#E2E_Engine_OperationContext_Screen). Never throws: every caller maps `None` and `Closed` to its own failure. Upstream's `resolve`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `screen` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [CallWindow](/api/E2E.Electron/CallWindow/)

<a id="E2E_Electron_Windows_ScreenId_"></a>
<a id="E2E_Electron_Windows_ScreenId_E2E_Electron_AppWindow_"></a>

### ScreenId(AppWindow)


```csharp
public static string ScreenId(AppWindow window)
```


The id a window has as a screen ([Screen](/api/E2E.Engine/OperationContext/#E2E_Engine_OperationContext_Screen)): its serial, which no later window of the worker gets. Upstream's `screenId`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `window` | [AppWindow](/api/E2E.Electron/AppWindow/) |  |

**Returns:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Electron_Windows_ScreensAsync_"></a>
<a id="E2E_Electron_Windows_ScreensAsync_System_Func_E2E_Electron_AppWindow_System_Threading_Tasks_Task_System_String___"></a>

### `ScreensAsync(Func<AppWindow, Task<string>>)`


```csharp
public Task<IReadOnlyList<EngineScreen>> ScreensAsync(Func<AppWindow, Task<string>> title)
```


`screens.list`: the open windows in the order they opened, each with the id that names it in an operation. The titles are read at
once, so a busy window's, which is waited for, holds no other window's back; a window that closed during the wait is left out, and which
is shown and first is read after it. Upstream's `screens`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `title` | [Func&lt;AppWindow, Task&lt;string&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-2) |  |

**Returns:** [Task&lt;IReadOnlyList&lt;EngineScreen&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Electron_Windows_Show_"></a>
<a id="E2E_Electron_Windows_Show_System_Int32_"></a>

### Show(int)


```csharp
public AppWindow Show(int index)
```


Shows the open window at `index`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `index` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |

**Returns:** [AppWindow](/api/E2E.Electron/AppWindow/)

<a id="E2E_Electron_Windows_StartOn_"></a>
<a id="E2E_Electron_Windows_StartOn_E2E_Electron_AppWindow_"></a>

### StartOn(AppWindow)


```csharp
public void StartOn(AppWindow window)
```


The window a launch ended on: the one [FirstScreen](/api/E2E.Engine/OperationContext/#E2E_Engine_OperationContext_FirstScreen) names, though a splash or a blank window was registered before it. Upstream's `startOn`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `window` | [AppWindow](/api/E2E.Electron/AppWindow/) |  |
