---
title: "ServerEnvFunction"
description: "Builds a server's variables, called once each time the server starts (the function form of upstream's env). A null value is dropped."
editUrl: false
prev: false
next: false
sidebar:
  label: "ServerEnvFunction"
  hidden: true
---

<a id="E2E_ServerEnvFunction"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public delegate Task<IReadOnlyDictionary<string, string?>> ServerEnvFunction(ServerContext context, CancellationToken cancellationToken)
```


Builds a server's variables, called once each time the server starts (the function form of upstream's `env`). A null value is dropped.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `context` | [ServerContext](/api/E2E/ServerContext/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;IReadOnlyDictionary&lt;string, string&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Config/Server.cs)
