---
title: "EngineSessionHandle"
description: "One isolated handle Open returns, and every operation on it (upstream's EngineSessionHandle, engine/index.ts). What it declares is what the target can do whi..."
editUrl: false
prev: false
next: false
sidebar:
  label: "EngineSessionHandle"
  hidden: true
---

<a id="E2E_Engine_EngineSessionHandle"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record EngineSessionHandle : IEquatable<EngineSessionHandle>
```


One isolated handle [Open](/api/E2E.Engine/EngineWorker/#E2E_Engine_EngineWorker_Open) returns, and every operation on it (upstream's `EngineSessionHandle`,
`engine/index.ts`). What it declares is what the target can do while it is open: a member it leaves out fails with
`UNSUPPORTED_CAPABILITY` when a test reaches for it. Every operation takes its [EngineCall](/api/E2E.Engine/EngineCall/) last. .NET-only shape: an
optional TypeScript method is a nullable delegate property, so a handle that declares half a capability is representable and
[HandleShapeProblem(EngineSessionHandle)](/api/E2E.Engine/EngineResults/#E2E_Engine_EngineResults_HandleShapeProblem_E2E_Engine_EngineSessionHandle_) reports it.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;EngineSessionHandle&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/EngineSessionHandle.cs)

## Properties

<a id="E2E_Engine_EngineSessionHandle_Actions_"></a>
<a id="E2E_Engine_EngineSessionHandle_Actions"></a>

### Actions


```csharp
public EngineActions? Actions { get; init; }
```


What [Perform](#E2E_Engine_EngineSessionHandle_Perform) honors. Required with it.

**Value:** [EngineActions](/api/E2E.Engine/EngineActions/)

<a id="E2E_Engine_EngineSessionHandle_Artifacts_"></a>
<a id="E2E_Engine_EngineSessionHandle_Artifacts"></a>

### Artifacts


```csharp
public EngineArtifacts? Artifacts { get; init; }
```


Screenshots and videos.

**Value:** [EngineArtifacts](/api/E2E.Engine/EngineArtifacts/)

<a id="E2E_Engine_EngineSessionHandle_Back_"></a>
<a id="E2E_Engine_EngineSessionHandle_Back"></a>

### Back


```csharp
public Func<EngineCall, Task>? Back { get; init; }
```


Navigates back once in the surface's history.

**Value:** [Func&lt;EngineCall, Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-2)

<a id="E2E_Engine_EngineSessionHandle_CloseApp_"></a>
<a id="E2E_Engine_EngineSessionHandle_CloseApp"></a>

### CloseApp


```csharp
public Func<EngineCall, Task>? CloseApp { get; init; }
```


Closes every tab and keeps the context, its storage, routes, and scripts with it: the next navigation opens a fresh first tab (upstream's `closeApp`).

**Value:** [Func&lt;EngineCall, Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-2)

<a id="E2E_Engine_EngineSessionHandle_Dispose_"></a>
<a id="E2E_Engine_EngineSessionHandle_Dispose"></a>

### Dispose


```csharp
public Func<EngineDisposeOptions, Task>? Dispose { get; init; }
```


Releases what the handle holds. Required: a handle without it can never be closed. Upstream's `dispose`.

**Value:** [Func&lt;EngineDisposeOptions, Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-2)

<a id="E2E_Engine_EngineSessionHandle_DomClasses_"></a>
<a id="E2E_Engine_EngineSessionHandle_DomClasses"></a>

### DomClasses


```csharp
public bool? DomClasses { get; init; }
```


Located nodes are DOM elements: `toHaveScreenshot`'s `mask` covers a match that has a box, hidden ones too, as Playwright's
in-page overlays cover elements. A match inside a nested document is still skipped while hidden. Upstream's `domClasses`.

**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Engine_EngineSessionHandle_Errors_"></a>
<a id="E2E_Engine_EngineSessionHandle_Errors"></a>

### Errors


```csharp
public bool? Errors { get; init; }
```


The handle reports each error the app did not catch as an [EngineEvent.PageError](/api/E2E.Engine/EngineEvent.PageError/) event with its `Error` parts, for
[Errors](/api/E2E/App/#E2E_App_Errors) and [Errors](/api/E2E/WindowScreen/#E2E_WindowScreen_Errors). Without it those fail with `UNSUPPORTED_CAPABILITY`.

**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Engine_EngineSessionHandle_Extend_"></a>
<a id="E2E_Engine_EngineSessionHandle_Extend"></a>

### Extend


```csharp
public Func<EngineStepFactory, Screen, EngineExtension>? Extend { get; init; }
```


Platform-specific test APIs (`Context`, `Metadata`, `App`, `Screen`, `Keyboard`) and agent tools (`AgentTools`), built
over this handle for an attempt's fixtures. Core may call it more than once, within an attempt and across the attempts a reused handle
serves, so it keeps no state of its own: state that must outlive one call lives on the handle. The [EngineStepFactory](/api/E2E.Engine/EngineStepFactory/) is bound
to that call's step recorder and budgets. The [Screen](/api/E2E/Screen/) is the focused screen, whichever it is when a call runs, as the
context's members act on: build a locator over it with `CustomLocator`.

**Value:** [Func&lt;EngineStepFactory, Screen, EngineExtension&gt;](https://learn.microsoft.com/dotnet/api/system.func-3)

<a id="E2E_Engine_EngineSessionHandle_Flush_"></a>
<a id="E2E_Engine_EngineSessionHandle_Flush"></a>

### Flush


```csharp
public Func<EngineCall, Task>? Flush { get; init; }
```


Waits for in-flight background handlers before the harness captures failure evidence and fixes the verdict.

**Value:** [Func&lt;EngineCall, Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-2)

<a id="E2E_Engine_EngineSessionHandle_Info_"></a>
<a id="E2E_Engine_EngineSessionHandle_Info"></a>

### Info


```csharp
public Func<EngineCall, Task<IReadOnlyDictionary<string, string>>>? Info { get; init; }
```


Facts about what the handle runs on, for the trace page: `{ browser: 'chromium 141' }`. Read once the handle opens and again as each
attempt settles; each read has 5 seconds.

**Value:** [Func&lt;EngineCall, Task&lt;IReadOnlyDictionary&lt;string, string&gt;&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-2)

<a id="E2E_Engine_EngineSessionHandle_Keyboard_"></a>
<a id="E2E_Engine_EngineSessionHandle_Keyboard"></a>

### Keyboard


```csharp
public EngineKeyboard? Keyboard { get; init; }
```


Requires [Observe](#E2E_Engine_EngineSessionHandle_Observe). Input to whatever holds focus.

**Value:** [EngineKeyboard](/api/E2E.Engine/EngineKeyboard/)

<a id="E2E_Engine_EngineSessionHandle_Locate_"></a>
<a id="E2E_Engine_EngineSessionHandle_Locate"></a>

### Locate


```csharp
public Func<LocatorExpression, EngineCall, Task<IReadOnlyList<SemanticNode>>>? Locate { get; init; }
```


Requires [Observe](#E2E_Engine_EngineSessionHandle_Observe). Resolves one expression to the nodes it currently matches, once, immediately: the harness owns polling,
strictness, and staleness.

**Value:** [Func&lt;LocatorExpression, EngineCall, Task&lt;IReadOnlyList&lt;SemanticNode&gt;&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-3)

<a id="E2E_Engine_EngineSessionHandle_Logs_"></a>
<a id="E2E_Engine_EngineSessionHandle_Logs"></a>

### Logs


```csharp
public bool? Logs { get; init; }
```


The handle reports what the app writes to its console as [EngineEvent.Console](/api/E2E.Engine/EngineEvent.Console/) events, each with its `ScreenId` (and
`FirstScreen`) where the handle has screens, for [Logs](/api/E2E/App/#E2E_App_Logs) and [Logs](/api/E2E/WindowScreen/#E2E_WindowScreen_Logs). Without it those fail with
`UNSUPPORTED_CAPABILITY`.

**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Engine_EngineSessionHandle_MeasureViewportIntersection_"></a>
<a id="E2E_Engine_EngineSessionHandle_MeasureViewportIntersection"></a>

### MeasureViewportIntersection


```csharp
public Func<NodeRef, EngineCall, Task<ViewportIntersection>>? MeasureViewportIntersection { get; init; }
```


Requires [Locate](#E2E_Engine_EngineSessionHandle_Locate). How much of a node [Locate](#E2E_Engine_EngineSessionHandle_Locate) returned is inside the viewport, without scrolling.

**Value:** [Func&lt;NodeRef, EngineCall, Task&lt;ViewportIntersection&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-3)

<a id="E2E_Engine_EngineSessionHandle_Navigate_"></a>
<a id="E2E_Engine_EngineSessionHandle_Navigate"></a>

### Navigate


```csharp
public Func<EngineNavigateOptions, EngineCall, Task>? Navigate { get; init; }
```


Opens a URL as the test or the agent wrote it. A path with nothing to resolve against is `APP_URL_REQUIRED`, a refused scheme `POLICY_DENIED`.

**Value:** [Func&lt;EngineNavigateOptions, EngineCall, Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-3)

<a id="E2E_Engine_EngineSessionHandle_Observe_"></a>
<a id="E2E_Engine_EngineSessionHandle_Observe"></a>

### Observe


```csharp
public Func<ObserveOptions?, EngineCall, Task<EngineSnapshot>>? Observe { get; init; }
```


One fresh semantic snapshot of the surface.

**Value:** [Func&lt;ObserveOptions, EngineCall, Task&lt;EngineSnapshot&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-3)

<a id="E2E_Engine_EngineSessionHandle_OpenApp_"></a>
<a id="E2E_Engine_EngineSessionHandle_OpenApp"></a>

### OpenApp


```csharp
public Func<object?, EngineCall, Task>? OpenApp { get; init; }
```


Launches or foregrounds the app the handle drives, a pinned app or a browser's page, for `App.OpenAsync(options)`. The options
object is the engine-specific options of `App.OpenAsync(options)`, as upstream's `openApp(options, call)` takes.

**Value:** [Func&lt;object, EngineCall, Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-3)

<a id="E2E_Engine_EngineSessionHandle_Perform_"></a>
<a id="E2E_Engine_EngineSessionHandle_Perform"></a>

### Perform


```csharp
public Func<NodeRef, LocatorAction, EngineCall, Task>? Perform { get; init; }
```


Requires [Observe](#E2E_Engine_EngineSessionHandle_Observe). One action on a ref this engine minted, with the platform's actionability checks. Throw a retryable
`NODE_STALE` when the ref no longer binds and `ACTION_MAY_HAVE_COMMITTED` when input may have reached the app. Declared with [Actions](#E2E_Engine_EngineSessionHandle_Actions).

**Value:** [Func&lt;NodeRef, LocatorAction, EngineCall, Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-4)

<a id="E2E_Engine_EngineSessionHandle_PerformAt_"></a>
<a id="E2E_Engine_EngineSessionHandle_PerformAt"></a>

### PerformAt


```csharp
public Func<Point, PointerAction, EngineCall, Task>? PerformAt { get; init; }
```


Requires [Observe](#E2E_Engine_EngineSessionHandle_Observe). One pointer action at a viewport point, with no node behind it. Declared with [PointerActions](#E2E_Engine_EngineSessionHandle_PointerActions).

**Value:** [Func&lt;Point, PointerAction, EngineCall, Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-4)

<a id="E2E_Engine_EngineSessionHandle_PointerActions_"></a>
<a id="E2E_Engine_EngineSessionHandle_PointerActions"></a>

### PointerActions


```csharp
public EnginePointerActions? PointerActions { get; init; }
```


What [PerformAt](#E2E_Engine_EngineSessionHandle_PerformAt) honors. Required with it.

**Value:** [EnginePointerActions](/api/E2E.Engine/EnginePointerActions/)

<a id="E2E_Engine_EngineSessionHandle_Reset_"></a>
<a id="E2E_Engine_EngineSessionHandle_Reset"></a>

### Reset


```csharp
public Func<EngineCall, Task>? Reset { get; init; }
```


Clears persisted storage and recreates the app's execution, as [Restart](#E2E_Engine_EngineSessionHandle_Restart) does.

**Value:** [Func&lt;EngineCall, Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-2)

<a id="E2E_Engine_EngineSessionHandle_Resize_"></a>
<a id="E2E_Engine_EngineSessionHandle_Resize"></a>

### Resize


```csharp
public Func<ViewportSize, EngineCall, Task>? Resize { get; init; }
```


Sets the viewport in CSS pixels, for this screen and every one opened after it.

**Value:** [Func&lt;ViewportSize, EngineCall, Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-3)

<a id="E2E_Engine_EngineSessionHandle_Restart_"></a>
<a id="E2E_Engine_EngineSessionHandle_Restart"></a>

### Restart


```csharp
public Func<EngineCall, Task>? Restart { get; init; }
```


Recreates the app's execution, keeping persisted storage.

**Value:** [Func&lt;EngineCall, Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-2)

<a id="E2E_Engine_EngineSessionHandle_Screens_"></a>
<a id="E2E_Engine_EngineSessionHandle_Screens"></a>

### Screens


```csharp
public EngineScreens? Screens { get; init; }
```


Requires [Observe](#E2E_Engine_EngineSessionHandle_Observe). The handle's tabs or windows, each addressable.

**Value:** [EngineScreens](/api/E2E.Engine/EngineScreens/)

<a id="E2E_Engine_EngineSessionHandle_Storage_"></a>
<a id="E2E_Engine_EngineSessionHandle_Storage"></a>

### Storage


```csharp
public EngineStorage? Storage { get; init; }
```


Reads and replaces persisted app or browser storage.

**Value:** [EngineStorage](/api/E2E.Engine/EngineStorage/)
