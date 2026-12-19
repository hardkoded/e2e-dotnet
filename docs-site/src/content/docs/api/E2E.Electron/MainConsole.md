---
title: "MainConsole"
description: "One line the main process wrote to its console, and where in its code. Upstream's MainConsole."
editUrl: false
prev: false
next: false
sidebar:
  label: "MainConsole"
  hidden: true
---

<a id="E2E_Electron_MainConsole"></a>

Namespace: [E2E.Electron](/api/E2E.Electron/)


```csharp
public delegate void MainConsole(string type, string text, LogLocation? location)
```


One line the main process wrote to its console, and where in its code. Upstream's `MainConsole`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `type` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `text` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `location` | [LogLocation](/api/E2E/LogLocation/) |  |

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/MainProcess.cs)
