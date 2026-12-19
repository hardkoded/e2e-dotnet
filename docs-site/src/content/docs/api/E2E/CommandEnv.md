---
title: "CommandEnv"
description: "The function that builds app.command.env from the services (upstream's env function, types.ts CommandConfig). The run calls it once for each distinct set of..."
editUrl: false
prev: false
next: false
sidebar:
  label: "CommandEnv"
  hidden: true
---

<a id="E2E_CommandEnv"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public delegate Task<IReadOnlyDictionary<string, string?>> CommandEnv(ServiceValues services, CancellationToken cancellationToken)
```


The function that builds `app.command.env` from the services (upstream's `env` function, `types.ts` `CommandConfig`).
The run calls it once for each distinct set of services its targets see, after the services start and before any app command starts, and
checks what it returns like an `env` object.
A null value is dropped, so the app keeps the variable it inherits. `cancellationToken` is cancelled when the run is.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `services` | [ServiceValues](/api/E2E/ServiceValues/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;IReadOnlyDictionary&lt;string, string&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Config/Service.cs)
