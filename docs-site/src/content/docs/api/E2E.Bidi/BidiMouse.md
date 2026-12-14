---
title: "BidiMouse"
description: "Pointer input for the shown tab, in viewport CSS pixels. Upstream's mouse object of BidiBrowser."
editUrl: false
prev: false
next: false
sidebar:
  label: "BidiMouse"
  hidden: true
---

<a id="E2E_Bidi_BidiMouse"></a>

Namespace: [E2E.Bidi](/api/E2E.Bidi/)


```csharp
public sealed class BidiMouse
```


Pointer input for the shown tab, in viewport CSS pixels. Upstream's `mouse` object of `BidiBrowser`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Bidi/Browser.cs)

## Methods

<a id="E2E_Bidi_BidiMouse_DownAsync_"></a>
<a id="E2E_Bidi_BidiMouse_DownAsync_System_Threading_CancellationToken_"></a>

### DownAsync(CancellationToken)


```csharp
public Task DownAsync(CancellationToken cancellationToken = default)
```


Presses the primary pointer button. Upstream's `down`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Bidi_BidiMouse_MoveAsync_"></a>
<a id="E2E_Bidi_BidiMouse_MoveAsync_System_Double_System_Double_System_Threading_CancellationToken_"></a>

### MoveAsync(double, double, CancellationToken)


```csharp
public Task MoveAsync(double x, double y, CancellationToken cancellationToken = default)
```


Moves the pointer. Upstream's `move`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `x` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |
| `y` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Bidi_BidiMouse_UpAsync_"></a>
<a id="E2E_Bidi_BidiMouse_UpAsync_System_Threading_CancellationToken_"></a>

### UpAsync(CancellationToken)


```csharp
public Task UpAsync(CancellationToken cancellationToken = default)
```


Releases the primary pointer button. Upstream's `up`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Bidi_BidiMouse_WheelAsync_"></a>
<a id="E2E_Bidi_BidiMouse_WheelAsync_System_Double_System_Double_System_Threading_CancellationToken_"></a>

### WheelAsync(double, double, CancellationToken)


```csharp
public Task WheelAsync(double deltaX, double deltaY, CancellationToken cancellationToken = default)
```


Scrolls the pointer wheel. Upstream's `wheel`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `deltaX` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |
| `deltaY` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)
