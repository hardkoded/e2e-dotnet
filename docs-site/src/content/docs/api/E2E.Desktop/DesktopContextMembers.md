---
title: "DesktopContextMembers"
description: "What a desktop target adds to its context, read with context.Members<DesktopContextMembers>(): CloseAppAsync() and Keyboard. The window calls are left out, s..."
editUrl: false
prev: false
next: false
sidebar:
  label: "DesktopContextMembers"
  hidden: true
---

<a id="E2E_Desktop_DesktopContextMembers"></a>

Namespace: [E2E.Desktop](/api/E2E.Desktop/)


```csharp
public sealed class DesktopContextMembers
```


What a desktop target adds to its `context`, read with `context.Members<DesktopContextMembers>()`: `CloseAppAsync()` and
`Keyboard`. The window calls are left out, since the core context's `ScreensAsync` and `WaitForScreenAsync` replace them. Each call
is a `context.<method>` step. Upstream's `DesktopContext` (`desktop/fixtures.ts`); upstream copies these onto `context`,
which a C# object cannot take at run time.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/DesktopContext.cs)

## Properties

<a id="E2E_Desktop_DesktopContextMembers_Keyboard_"></a>
<a id="E2E_Desktop_DesktopContextMembers_Keyboard"></a>

### Keyboard


```csharp
public DesktopKeyboard Keyboard { get; }
```


The keyboard, for whatever has focus in the active window.

**Value:** [DesktopKeyboard](/api/E2E.Desktop/DesktopKeyboard/)

## Methods

<a id="E2E_Desktop_DesktopContextMembers_CloseAppAsync_"></a>
<a id="E2E_Desktop_DesktopContextMembers_CloseAppAsync_System_Threading_CancellationToken_"></a>

### CloseAppAsync(CancellationToken)


```csharp
public Task CloseAppAsync(CancellationToken cancellationToken = default)
```


Quits the app. `app.open()` launches it again; every test ends with it quit.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)
