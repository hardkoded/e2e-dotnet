---
title: "ElectronMouse"
description: "Pointer input to one window of an Electron app, in viewport CSS pixels. Each call is a screen.mouse.<method> step. Upstream's ElectronMouse (fixtures.ts), bu..."
editUrl: false
prev: false
next: false
sidebar:
  label: "ElectronMouse"
  hidden: true
---

<a id="E2E_Electron_ElectronMouse"></a>

Namespace: [E2E.Electron](/api/E2E.Electron/)


```csharp
public sealed class ElectronMouse
```


Pointer input to one window of an Electron app, in viewport CSS pixels. Each call is a `screen.mouse.<method>` step. Upstream's
`ElectronMouse` (`fixtures.ts`), built by `createMouse` of `input-members.ts`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/InputMembers.cs)

## Methods

<a id="E2E_Electron_ElectronMouse_DownAsync_"></a>
<a id="E2E_Electron_ElectronMouse_DownAsync_E2E_Electron_Cdp_MouseButton_System_Threading_CancellationToken_"></a>

### DownAsync(MouseButton, CancellationToken)


```csharp
public Task DownAsync(MouseButton button = MouseButton.Left, CancellationToken cancellationToken = default)
```


Presses a button where the pointer is; the left one by default. Upstream's `down`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `button` | [MouseButton](/api/E2E.Electron.Cdp/MouseButton/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_ElectronMouse_MoveAsync_"></a>
<a id="E2E_Electron_ElectronMouse_MoveAsync_System_Double_System_Double_System_Threading_CancellationToken_"></a>

### MoveAsync(double, double, CancellationToken)


```csharp
public Task MoveAsync(double x, double y, CancellationToken cancellationToken = default)
```


Moves the pointer to a point of the viewport. Upstream's `move`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `x` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |
| `y` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_ElectronMouse_UpAsync_"></a>
<a id="E2E_Electron_ElectronMouse_UpAsync_E2E_Electron_Cdp_MouseButton_System_Threading_CancellationToken_"></a>

### UpAsync(MouseButton, CancellationToken)


```csharp
public Task UpAsync(MouseButton button = MouseButton.Left, CancellationToken cancellationToken = default)
```


Releases a button where the pointer is; the left one by default. Upstream's `up`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `button` | [MouseButton](/api/E2E.Electron.Cdp/MouseButton/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_ElectronMouse_WheelAsync_"></a>
<a id="E2E_Electron_ElectronMouse_WheelAsync_System_Double_System_Double_System_Threading_CancellationToken_"></a>

### WheelAsync(double, double, CancellationToken)


```csharp
public Task WheelAsync(double deltaX, double deltaY, CancellationToken cancellationToken = default)
```


Scrolls by a wheel turn where the pointer is. Upstream's `wheel`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `deltaX` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |
| `deltaY` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)
