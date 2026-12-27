---
title: "WebMouse"
description: "Pointer input on one tab, in CSS pixels, whether or not it is the active one. Read as screen.Members<WebScreenMembers>().Mouse. A call the page does not answ..."
editUrl: false
prev: false
next: false
sidebar:
  label: "WebMouse"
  hidden: true
---

<a id="E2E_Engine_WebMouse"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed class WebMouse
```


Pointer input on one tab, in CSS pixels, whether or not it is the active one. Read as `screen.Members<WebScreenMembers>().Mouse`.
A call the page does not answer within the action timeout fails with `ACTION_MAY_HAVE_COMMITTED`: the input may have reached the page.
Upstream's `WebMouse` (`web/fixtures.ts`), built by `tabMouse` of `web/page-members.ts`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/PageMembers.cs)

## Methods

<a id="E2E_Engine_WebMouse_DownAsync_"></a>
<a id="E2E_Engine_WebMouse_DownAsync_System_Threading_CancellationToken_"></a>

### DownAsync(CancellationToken)


```csharp
public Task DownAsync(CancellationToken cancellationToken = default)
```


Presses the primary pointer button.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Engine_WebMouse_MoveAsync_"></a>
<a id="E2E_Engine_WebMouse_MoveAsync_System_Single_System_Single_System_Threading_CancellationToken_"></a>

### MoveAsync(float, float, CancellationToken)


```csharp
public Task MoveAsync(float x, float y, CancellationToken cancellationToken = default)
```


Moves the pointer.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `x` | [float](https://learn.microsoft.com/dotnet/api/system.single) |  |
| `y` | [float](https://learn.microsoft.com/dotnet/api/system.single) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Engine_WebMouse_UpAsync_"></a>
<a id="E2E_Engine_WebMouse_UpAsync_System_Threading_CancellationToken_"></a>

### UpAsync(CancellationToken)


```csharp
public Task UpAsync(CancellationToken cancellationToken = default)
```


Releases the primary pointer button.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Engine_WebMouse_WheelAsync_"></a>
<a id="E2E_Engine_WebMouse_WheelAsync_System_Single_System_Single_System_Threading_CancellationToken_"></a>

### WheelAsync(float, float, CancellationToken)


```csharp
public Task WheelAsync(float deltaX, float deltaY, CancellationToken cancellationToken = default)
```


Scrolls the pointer wheel.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `deltaX` | [float](https://learn.microsoft.com/dotnet/api/system.single) |  |
| `deltaY` | [float](https://learn.microsoft.com/dotnet/api/system.single) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)
