---
title: "Touchscreen"
description: "The page's touchscreen, one finger, in viewport CSS pixels. Each event carries the modifiers the keyboard holds, as the mouse's do. A finger that is down is..."
editUrl: false
prev: false
next: false
sidebar:
  label: "Touchscreen"
  hidden: true
---

<a id="E2E_Electron_Cdp_Touchscreen"></a>

Namespace: [E2E.Electron.Cdp](/api/E2E.Electron.Cdp/)


```csharp
public sealed class Touchscreen
```


The page's touchscreen, one finger, in viewport CSS pixels. Each event carries the modifiers the keyboard holds, as the mouse's do. A
finger that is down is lifted with [EndAsync()](#E2E_Electron_Cdp_Touchscreen_EndAsync), or [CancelAsync()](#E2E_Electron_Cdp_Touchscreen_CancelAsync) when the gesture fails, so the app never reads
the failed gesture as a tap. Upstream's `Touchscreen`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/Cdp/Input.cs)

## Constructors

<a id="E2E_Electron_Cdp_Touchscreen__ctor_"></a>
<a id="E2E_Electron_Cdp_Touchscreen__ctor_E2E_Electron_Cdp_IInputTarget_E2E_Electron_Cdp_Keyboard_"></a>

### Touchscreen(IInputTarget, Keyboard)


```csharp
public Touchscreen(IInputTarget target, Keyboard keyboard)
```


The page's touchscreen, one finger, in viewport CSS pixels. Each event carries the modifiers the keyboard holds, as the mouse's do. A
finger that is down is lifted with [EndAsync()](#E2E_Electron_Cdp_Touchscreen_EndAsync), or [CancelAsync()](#E2E_Electron_Cdp_Touchscreen_CancelAsync) when the gesture fails, so the app never reads
the failed gesture as a tap. Upstream's `Touchscreen`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `target` | [IInputTarget](/api/E2E.Electron.Cdp/IInputTarget/) |  |
| `keyboard` | [Keyboard](/api/E2E.Electron.Cdp/Keyboard/) |  |

## Properties

<a id="E2E_Electron_Cdp_Touchscreen_Started_"></a>
<a id="E2E_Electron_Cdp_Touchscreen_Started"></a>

### Started


```csharp
public int Started { get; }
```


How many touches started; the last one owns the finger. Upstream's `started`.

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

## Methods

<a id="E2E_Electron_Cdp_Touchscreen_CancelAsync_"></a>
<a id="E2E_Electron_Cdp_Touchscreen_CancelAsync"></a>

### CancelAsync()


```csharp
public Task CancelAsync()
```


Cancels the touch, as the system does when it takes a gesture over. Upstream's `cancel`.

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_Cdp_Touchscreen_EndAsync_"></a>
<a id="E2E_Electron_Cdp_Touchscreen_EndAsync"></a>

### EndAsync()


```csharp
public Task EndAsync()
```


Lifts the finger. Upstream's `end`.

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_Cdp_Touchscreen_MoveAsync_"></a>
<a id="E2E_Electron_Cdp_Touchscreen_MoveAsync_System_Double_System_Double_System_Nullable_System_Double__"></a>

### MoveAsync(double, double, double?)


```csharp
public Task MoveAsync(double x, double y, double? at = null)
```


Moves the finger to a point. Upstream's `move`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `x` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |
| `y` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |
| `at` | [double](https://learn.microsoft.com/dotnet/api/system.double)? |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_Cdp_Touchscreen_StartAsync_"></a>
<a id="E2E_Electron_Cdp_Touchscreen_StartAsync_System_Double_System_Double_System_Nullable_System_Double__"></a>

### StartAsync(double, double, double?)


```csharp
public Task StartAsync(double x, double y, double? at = null)
```


Puts the finger down at a point, as the next touch. Upstream's `start`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `x` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |
| `y` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |
| `at` | [double](https://learn.microsoft.com/dotnet/api/system.double)? |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)
