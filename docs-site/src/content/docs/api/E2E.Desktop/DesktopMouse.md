---
title: "DesktopMouse"
description: "Physical pointer input to one window, in window points (from its top-left corner). Requires PhysicalInput. Each call is a screen.mouse.<method> step. Upstrea..."
editUrl: false
prev: false
next: false
sidebar:
  label: "DesktopMouse"
  hidden: true
---

<a id="E2E_Desktop_DesktopMouse"></a>

Namespace: [E2E.Desktop](/api/E2E.Desktop/)


```csharp
public sealed class DesktopMouse
```


Physical pointer input to one window, in window points (from its top-left corner). Requires [PhysicalInput](/api/E2E.Desktop/DesktopOptions/#E2E_Desktop_DesktopOptions_PhysicalInput).
Each call is a `screen.mouse.<method>` step. Upstream's `DesktopMouse` (`fixtures.ts`), built by
`createDesktopMouse` of `mouse.ts`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/DesktopMouse.cs)

## Methods

<a id="E2E_Desktop_DesktopMouse_DownAsync_"></a>
<a id="E2E_Desktop_DesktopMouse_DownAsync_E2E_Desktop_DesktopMouseButtonOptions_System_Threading_CancellationToken_"></a>

### DownAsync(DesktopMouseButtonOptions?, CancellationToken)


```csharp
public Task DownAsync(DesktopMouseButtonOptions? options = null, CancellationToken cancellationToken = default)
```


Presses a button where the pointer is in this window, without releasing it; call `MoveAsync` first. The left button by
default. Upstream's `down`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [DesktopMouseButtonOptions](/api/E2E.Desktop/DesktopMouseButtonOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Desktop_DesktopMouse_MoveAsync_"></a>
<a id="E2E_Desktop_DesktopMouse_MoveAsync_System_Double_System_Double_E2E_Desktop_DesktopMouseMoveOptions_System_Threading_CancellationToken_"></a>

### MoveAsync(double, double, DesktopMouseMoveOptions?, CancellationToken)


```csharp
public Task MoveAsync(double x, double y, DesktopMouseMoveOptions? options = null, CancellationToken cancellationToken = default)
```


Moves the real pointer to a point of this window. While a button is held down it sends drag events, so the app gets continuous drag
updates and stays paused in the drag until `UpAsync`. Upstream's `move`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `x` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |
| `y` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |
| `options` | [DesktopMouseMoveOptions](/api/E2E.Desktop/DesktopMouseMoveOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Desktop_DesktopMouse_UpAsync_"></a>
<a id="E2E_Desktop_DesktopMouse_UpAsync_E2E_Desktop_DesktopMouseButtonOptions_System_Threading_CancellationToken_"></a>

### UpAsync(DesktopMouseButtonOptions?, CancellationToken)


```csharp
public Task UpAsync(DesktopMouseButtonOptions? options = null, CancellationToken cancellationToken = default)
```


Releases a button held on this screen (the screen that pressed it or last dragged it); the left button by default. A button that is
not held on this screen does nothing. Upstream's `up`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [DesktopMouseButtonOptions](/api/E2E.Desktop/DesktopMouseButtonOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)
