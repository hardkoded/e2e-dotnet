---
title: "Mouse"
description: "The page's mouse, in viewport CSS pixels. A press that moves over a draggable element starts an HTML drag, which Chromium carries through from these events a..."
editUrl: false
prev: false
next: false
sidebar:
  label: "Mouse"
  hidden: true
---

<a id="E2E_Electron_Cdp_Mouse"></a>

Namespace: [E2E.Electron.Cdp](/api/E2E.Electron.Cdp/)


```csharp
public sealed class Mouse
```


The page's mouse, in viewport CSS pixels. A press that moves over a draggable element starts an HTML drag, which Chromium carries
through from these events alone: the moves after it are its `dragover`, and the release its `drop`. Upstream's
`Mouse`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/Cdp/Input.cs)

## Constructors

<a id="E2E_Electron_Cdp_Mouse__ctor_"></a>
<a id="E2E_Electron_Cdp_Mouse__ctor_E2E_Electron_Cdp_IInputTarget_E2E_Electron_Cdp_Keyboard_E2E_Electron_Cdp_HeldInput_"></a>

### Mouse(IInputTarget, Keyboard, HeldInput)


```csharp
public Mouse(IInputTarget target, Keyboard keyboard, HeldInput shared)
```


The page's mouse, in viewport CSS pixels. A press that moves over a draggable element starts an HTML drag, which Chromium carries
through from these events alone: the moves after it are its `dragover`, and the release its `drop`. Upstream's
`Mouse`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `target` | [IInputTarget](/api/E2E.Electron.Cdp/IInputTarget/) |  |
| `keyboard` | [Keyboard](/api/E2E.Electron.Cdp/Keyboard/) |  |
| `shared` | [HeldInput](/api/E2E.Electron.Cdp/HeldInput/) |  |

## Methods

<a id="E2E_Electron_Cdp_Mouse_ClickAsync_"></a>
<a id="E2E_Electron_Cdp_Mouse_ClickAsync_System_Double_System_Double_E2E_Electron_Cdp_MouseButton_System_Int32_"></a>

### ClickAsync(double, double, MouseButton, int)


```csharp
public Task ClickAsync(double x, double y, MouseButton button = MouseButton.Left, int clickCount = 1)
```


Moves to a point and clicks `clickCount` times, the events sent back to back as one gesture.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `x` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |
| `y` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |
| `button` | [MouseButton](/api/E2E.Electron.Cdp/MouseButton/) |  |
| `clickCount` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_Cdp_Mouse_DownAsync_"></a>
<a id="E2E_Electron_Cdp_Mouse_DownAsync_E2E_Electron_Cdp_MouseButton_System_Int32_System_Boolean_"></a>

### DownAsync(MouseButton, int, bool)


```csharp
public Task DownAsync(MouseButton button = MouseButton.Left, int clickCount = 1, bool local = false)
```


Presses a button where the pointer is; `local` keeps a gesture's own press on this page alone.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `button` | [MouseButton](/api/E2E.Electron.Cdp/MouseButton/) |  |
| `clickCount` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |
| `local` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_Cdp_Mouse_MoveAsync_"></a>
<a id="E2E_Electron_Cdp_Mouse_MoveAsync_System_Double_System_Double_"></a>

### MoveAsync(double, double)


```csharp
public Task MoveAsync(double x, double y)
```


Moves the pointer.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `x` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |
| `y` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_Cdp_Mouse_Reset_"></a>
<a id="E2E_Electron_Cdp_Mouse_Reset"></a>

### Reset()


```csharp
public void Reset()
```


Forgets the buttons held on this page once it closes or its renderer crashes.

<a id="E2E_Electron_Cdp_Mouse_UpAsync_"></a>
<a id="E2E_Electron_Cdp_Mouse_UpAsync_E2E_Electron_Cdp_MouseButton_System_Int32_System_Boolean_"></a>

### UpAsync(MouseButton, int, bool)


```csharp
public Task UpAsync(MouseButton button = MouseButton.Left, int clickCount = 1, bool local = false)
```


Releases a button where the pointer is. The release commits before its event is sent, and a gesture's own (`local`)
release also releases the button the test holds, as a tap does: one mouse serves every window.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `button` | [MouseButton](/api/E2E.Electron.Cdp/MouseButton/) |  |
| `clickCount` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |
| `local` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_Cdp_Mouse_WheelAsync_"></a>
<a id="E2E_Electron_Cdp_Mouse_WheelAsync_System_Double_System_Double_"></a>

### WheelAsync(double, double)


```csharp
public Task WheelAsync(double deltaX, double deltaY)
```


A wheel event where the pointer is.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `deltaX` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |
| `deltaY` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)
