---
title: "EngineCapabilities"
description: "Capabilities the harness reads off an engine. An engine never calls a model."
editUrl: false
prev: false
next: false
sidebar:
  label: "EngineCapabilities"
  hidden: true
---

<a id="E2E_Engine_EngineCapabilities"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
[Flags]
public enum EngineCapabilities
```


Capabilities the harness reads off an engine. An engine never calls a model.

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/IEngine.cs)

## Fields

<a id="E2E_Engine_EngineCapabilities_Actions"></a>

### Actions


```csharp
Actions = 2
```


**Value:** [EngineCapabilities](./)

<a id="E2E_Engine_EngineCapabilities_CloseApp"></a>

### CloseApp


```csharp
CloseApp = 1048576
```


`CloseAppAsync`, which `app.close()` needs: the engine closes
the app and keeps the context. Upstream's optional `engine.closeApp`.

**Value:** [EngineCapabilities](./)

<a id="E2E_Engine_EngineCapabilities_CloseTab"></a>

### CloseTab


```csharp
CloseTab = 16384
```


`CloseTabAsync`: the engine closes an open tab, which the agent's
`close_tab` tool needs. .NET-only name for upstream's optional `session.closeTab`, whose being defined lists the
`closeTab` verb; C# has no optional member to test, so this declares it.

**Value:** [EngineCapabilities](./)

<a id="E2E_Engine_EngineCapabilities_DomClasses"></a>

### DomClasses


```csharp
DomClasses = 2097152
```


Located nodes are DOM elements: `toHaveScreenshot`'s `mask` covers a match that has a box, hidden ones too, as Playwright's
in-page overlays cover elements. Upstream's `domClasses` on the handle.

**Value:** [EngineCapabilities](./)

<a id="E2E_Engine_EngineCapabilities_Errors"></a>

### Errors


```csharp
Errors = 524288
```


The engine reports each error the app did not catch as an [EngineEvent.PageError](/api/E2E.Engine/EngineEvent.PageError/) event with its `Error` parts, for
[Errors](/api/E2E/App/#E2E_App_Errors) and [Errors](/api/E2E/WindowScreen/#E2E_WindowScreen_Errors). Without it those fail with `UNSUPPORTED_CAPABILITY`. Upstream's `errors` on the handle.

**Value:** [EngineCapabilities](./)

<a id="E2E_Engine_EngineCapabilities_History"></a>

### History


```csharp
History = 32
```


[BackAsync(CancellationToken)](/api/E2E.Engine/IEngineSession/#E2E_Engine_IEngineSession_BackAsync_System_Threading_CancellationToken_).

**Value:** [EngineCapabilities](./)

<a id="E2E_Engine_EngineCapabilities_Keyboard"></a>

### Keyboard


```csharp
Keyboard = 8
```


**Value:** [EngineCapabilities](./)

<a id="E2E_Engine_EngineCapabilities_Location"></a>

### Location


```csharp
Location = 4
```


**Value:** [EngineCapabilities](./)

<a id="E2E_Engine_EngineCapabilities_Logs"></a>

### Logs


```csharp
Logs = 262144
```


The engine reports what the app writes to its console as [EngineEvent.Console](/api/E2E.Engine/EngineEvent.Console/) events, each with its `ScreenId` (and
`FirstScreen`) where the engine has screens, for [Logs](/api/E2E/App/#E2E_App_Logs) and [Logs](/api/E2E/WindowScreen/#E2E_WindowScreen_Logs). Without it those fail with
`UNSUPPORTED_CAPABILITY`. Upstream's `logs` on the handle.

**Value:** [EngineCapabilities](./)

<a id="E2E_Engine_EngineCapabilities_None"></a>

### None


```csharp
None = 0
```


**Value:** [EngineCapabilities](./)

<a id="E2E_Engine_EngineCapabilities_Observation"></a>

### Observation


```csharp
Observation = 1
```


**Value:** [EngineCapabilities](./)

<a id="E2E_Engine_EngineCapabilities_OpenLink"></a>

### OpenLink


```csharp
OpenLink = 65536
```


`OpenLinkAsync`: the engine opens a link in the app under test, which
`app.open(path)` needs on a target that declares `app.linkBase`. .NET-only name for upstream's optional `session.openLink`;
C# has no optional member to test, so this declares it.

**Value:** [EngineCapabilities](./)

<a id="E2E_Engine_EngineCapabilities_PinnedApp"></a>

### PinnedApp


```csharp
PinnedApp = 512
```


The engine opens no URL: `OpenAsync` relaunches the app the target pins. .NET-only name for upstream's
`launchesPinnedApp`, which tests for a session with a `restart` and no `open`; the port's `OpenAsync` is not optional.

**Value:** [EngineCapabilities](./)

<a id="E2E_Engine_EngineCapabilities_Resize"></a>

### Resize


```csharp
Resize = 4096
```


`ResizeAsync`: the engine sets the viewport size, which the
agent's `resize_viewport` tool needs. .NET-only name for upstream's optional `session.resize`, whose being defined lists the
`resize` verb; C# has no optional member to test, so this declares it.

**Value:** [EngineCapabilities](./)

<a id="E2E_Engine_EngineCapabilities_Screenshot"></a>

### Screenshot


```csharp
Screenshot = 64
```


[ScreenshotAsync(CancellationToken)](/api/E2E.Engine/IEngineSession/#E2E_Engine_IEngineSession_ScreenshotAsync_System_Threading_CancellationToken_), which `toHaveScreenshot` compares.

**Value:** [EngineCapabilities](./)

<a id="E2E_Engine_EngineCapabilities_Scroll"></a>

### Scroll


```csharp
Scroll = 16
```


The viewport swipe, [LocatorAction.Swipe](/api/E2E.Engine/LocatorAction.Swipe/), and [LocatorAction.ScrollIntoView](/api/E2E.Engine/LocatorAction.ScrollIntoView/).

**Value:** [EngineCapabilities](./)

<a id="E2E_Engine_EngineCapabilities_State"></a>

### State


```csharp
State = 2048
```


[CaptureStateAsync(CancellationToken)](/api/E2E.Engine/IEngineSession/#E2E_Engine_IEngineSession_CaptureStateAsync_System_Threading_CancellationToken_) and `RestoreStateAsync`: the engine saves and restores the
app's state, which a saved session needs. .NET-only name for upstream's optional `engine.state`, which the report records as
`stateCapability`; the report's `capabilities` does not list it.

**Value:** [EngineCapabilities](./)

<a id="E2E_Engine_EngineCapabilities_SwitchTab"></a>

### SwitchTab


```csharp
SwitchTab = 8192
```


`SwitchTabAsync`: the engine shows another open tab, which the
agent's `switch_tab` tool needs. .NET-only name for upstream's optional `session.switchTab`, whose being defined lists the
`switchTab` verb; C# has no optional member to test, so this declares it. Report the tabs with [Tabs](/api/E2E.Engine/Observation/#E2E_Engine_Observation_Tabs).

**Value:** [EngineCapabilities](./)

<a id="E2E_Engine_EngineCapabilities_TapModifiers"></a>

### TapModifiers


```csharp
TapModifiers = 128
```


The `Modifiers` of [LocatorAction.Tap](/api/E2E.Engine/LocatorAction.Tap/) and [LocatorAction.DoubleTap](/api/E2E.Engine/LocatorAction.DoubleTap/), and [LocatorAction.MultiTap](/api/E2E.Engine/LocatorAction.MultiTap/): keys held for the click.

**Value:** [EngineCapabilities](./)

<a id="E2E_Engine_EngineCapabilities_Upload"></a>

### Upload


```csharp
Upload = 1024
```


[LocatorAction.SetInputFiles](/api/E2E.Engine/LocatorAction.SetInputFiles/): the engine attaches files to a file input, or to a control that opens a file chooser. .NET-only
name for the `upload` verb an upstream engine lists in its `verbs`.

**Value:** [EngineCapabilities](./)

<a id="E2E_Engine_EngineCapabilities_Video"></a>

### Video


```csharp
Video = 256
```


[StartVideoAsync(CancellationToken)](/api/E2E.Engine/IEngineSession/#E2E_Engine_IEngineSession_StartVideoAsync_System_Threading_CancellationToken_) and [StopVideoAsync(CancellationToken)](/api/E2E.Engine/IEngineSession/#E2E_Engine_IEngineSession_StopVideoAsync_System_Threading_CancellationToken_): the engine can record the attempt as video.

**Value:** [EngineCapabilities](./)

<a id="E2E_Engine_EngineCapabilities_ViewportIntersection"></a>

### ViewportIntersection


```csharp
ViewportIntersection = 131072
```


`ViewportIntersectionAsync`: the engine measures how much of a
node is inside the viewport, which `ToBeInViewportAsync` needs. Upstream's `viewport-intersection` capability.

**Value:** [EngineCapabilities](./)
