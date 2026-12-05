---
title: "WindowTitle"
description: "Reads the OS window's title of a window's page; null for a view with no window of its own. Upstream's WindowTitle."
editUrl: false
prev: false
next: false
sidebar:
  label: "WindowTitle"
  hidden: true
---

<a id="E2E_Electron_WindowTitle"></a>

Namespace: [E2E.Electron](/api/E2E.Electron/)


```csharp
public delegate Task<string?> WindowTitle(PageTarget page)
```


Reads the OS window's title of a window's page; null for a view with no window of its own. Upstream's `WindowTitle`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `page` | [PageTarget](/api/E2E.Electron/PageTarget/) |  |

**Returns:** [Task&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/Windows.cs)
