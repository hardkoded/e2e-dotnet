---
title: "Windows"
description: "The running app's windows: the registry of the pages it opened, which one screen and the agent read, and the node refs that name a node in one. Port of upstr..."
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


The running app's windows: the registry of the pages it opened, which one `screen` and the agent read, and the node refs that name a
node in one. Port of upstream's `windows.ts`. The registry is read by operations and written by page events from other threads, so
each member holds a lock; upstream runs on one thread.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/obj/Release/net10.0/System.Text.RegularExpressions.Generator/System.Text.RegularExpressions.Generator.RegexGenerator/RegexGenerator.g.cs)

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

<a id="E2E_Electron_Windows_Bind_"></a>
<a id="E2E_Electron_Windows_Bind_E2E_Engine_NodeRef_"></a>

### Bind(NodeRef)


```csharp
public (AppWindow Window, int BackendNodeId) Bind(NodeRef nodeRef)
```


The window and backend node a ref names, or a stale error when it is gone or from another window.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `nodeRef` | [NodeRef](/api/E2E.Engine/NodeRef/) |  |

**Returns:** `(AppWindow Window, int BackendNodeId)`

<a id="E2E_Electron_Windows_Clear_"></a>
<a id="E2E_Electron_Windows_Clear"></a>

### Clear()


```csharp
public void Clear()
```


Forgets every window: the app quit.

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

<a id="E2E_Electron_Windows_Current_"></a>
<a id="E2E_Electron_Windows_Current"></a>

### Current()


```csharp
public AppWindow? Current()
```


The window `screen` and the agent read: the one chosen, else the first the app opened. Once that one closes, the window that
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

<a id="E2E_Electron_Windows_FindAsync_"></a>
<a id="E2E_Electron_Windows_FindAsync_E2E_Electron_WindowMatcher_E2E_Electron_WindowTitle_E2E_Engine_OperationContext_System_TimeProvider_"></a>

### FindAsync(WindowMatcher, WindowTitle, OperationContext, TimeProvider?)


```csharp
public Task<AppWindow> FindAsync(WindowMatcher which, WindowTitle windowTitle, OperationContext operation, TimeProvider? clock = null)
```


The first open window `which` matches, waiting for it to open until a little before the operation's deadline. It is not
shown: the caller activates it.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `which` | [WindowMatcher](/api/E2E.Electron/WindowMatcher/) | The matcher. |
| `windowTitle` | [WindowTitle](/api/E2E.Electron/WindowTitle/) | Reads the OS window's title of a page. |
| `operation` | [OperationContext](/api/E2E.Engine/OperationContext/) | The operation: its timeout bounds the wait. |
| `clock` | [TimeProvider](https://learn.microsoft.com/dotnet/api/system.timeprovider) | .NET-only: the clock the lookup reads, so a test can drive it. Default: the system's. |

**Returns:** [Task&lt;AppWindow&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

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

<a id="E2E_Electron_Windows_IsShownPage_"></a>
<a id="E2E_Electron_Windows_IsShownPage_E2E_Electron_PageTarget_"></a>

### IsShownPage(PageTarget)


```csharp
public bool IsShownPage(PageTarget page)
```


Whether a page is the window `screen` and the agent read.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `page` | [PageTarget](/api/E2E.Electron/PageTarget/) |  |

**Returns:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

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
<a id="E2E_Electron_Windows_NodeId_E2E_Electron_AppWindow_System_Int32_System_Int32_"></a>

### NodeId(AppWindow, int, int)


```csharp
public static string NodeId(AppWindow window, int generation, int backendNodeId)
```


The node id a window's node carries: the window's serial, which of its documents the node was read in, and the node's backend id.
`generation` is the page's when the read began, not when the id is made: a navigation may have landed in between.
Upstream's `nodeId`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `window` | [AppWindow](/api/E2E.Electron/AppWindow/) |  |
| `generation` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |
| `backendNodeId` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |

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

<a id="E2E_Electron_Windows_Require_"></a>
<a id="E2E_Electron_Windows_Require"></a>

### Require()


```csharp
public AppWindow Require()
```


The current window, or why there is none.

**Returns:** [AppWindow](/api/E2E.Electron/AppWindow/)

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
