---
title: "ElectronMenu"
description: "The app's menu bar, read and pressed through macOS accessibility with the menus closed, so nothing opens on screen and the app can stay in the background. ma..."
editUrl: false
prev: false
next: false
sidebar:
  label: "ElectronMenu"
  hidden: true
---

<a id="E2E_Electron_ElectronMenu"></a>

Namespace: [E2E.Electron](/api/E2E.Electron/)


```csharp
public sealed class ElectronMenu
```


The app's menu bar, read and pressed through macOS accessibility with the menus closed, so nothing opens on screen and the
app can stay in the background. macOS only, with Accessibility permission. Upstream's `ElectronMenu` (`fixtures.ts`);
its `electron.ts` builds the handle.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/Electron.cs)

## Methods

<a id="E2E_Electron_ElectronMenu_ClickAsync_"></a>
<a id="E2E_Electron_ElectronMenu_ClickAsync_System_Collections_Generic_IReadOnlyList_E2E_TextMatch__System_Nullable_System_TimeSpan__System_Threading_CancellationToken_"></a>

### `ClickAsync(IReadOnlyList<TextMatch>, TimeSpan?, CancellationToken)`


```csharp
public Task ClickAsync(IReadOnlyList<TextMatch> path, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
```


Presses the item a path of labels names, one per level from the menu bar down: a string matches a label exactly, a
[Regex](https://learn.microsoft.com/dotnet/api/system.text.regularexpressions.regex) is tested against it. Waits up to `timeout`, or else
the action timeout, for the item to be there and enabled, then runs it as choosing it from the open menu does. Fails with
`ACTION_FAILED` when it never is, and with `INVALID_ARGUMENT` when a level matches more than one item. Upstream's
`click(path, { timeout })`, whose options bag is `timeout`, as `WaitForWindowAsync` takes its own.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `path` | [IReadOnlyList&lt;TextMatch&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1) |  |
| `timeout` | [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Electron_ElectronMenu_ItemsAsync_"></a>
<a id="E2E_Electron_ElectronMenu_ItemsAsync_System_Threading_CancellationToken_"></a>

### ItemsAsync(CancellationToken)


```csharp
public Task<IReadOnlyList<ElectronMenuItem>> ItemsAsync(CancellationToken cancellationToken = default)
```


Every item of the menu bar, with their submenus, from the menu named for the app on. Items macOS adds (in Edit and
Window) are listed too. Hidden items, the system's Apple menu, and an item with no label (a separator, or one showing
only an icon) are not. Upstream's `items()`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;IReadOnlyList&lt;ElectronMenuItem&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)
