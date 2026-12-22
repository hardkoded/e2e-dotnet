---
title: "ServerArgsFunction"
description: "Builds a server's arguments, called once each time the server starts (the function form of upstream's args)."
editUrl: false
prev: false
next: false
sidebar:
  label: "ServerArgsFunction"
  hidden: true
---

<a id="E2E_ServerArgsFunction"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public delegate Task<IReadOnlyList<string>> ServerArgsFunction(ServerContext context, CancellationToken cancellationToken)
```


Builds a server's arguments, called once each time the server starts (the function form of upstream's `args`).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `context` | [ServerContext](/api/E2E/ServerContext/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;IReadOnlyList&lt;string&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Config/Server.cs)
