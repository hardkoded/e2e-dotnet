---
title: "Define"
description: "Config file helpers (upstream's config/define.ts)."
editUrl: false
prev: false
next: false
sidebar:
  label: "Define"
  hidden: true
---

<a id="E2E_Define"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public static class Define
```


Config file helpers (upstream's `config/define.ts`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Config/Service.cs)

## Methods

<a id="E2E_Define_DefineService_"></a>
<a id="E2E_Define_DefineService__1_System_Func_E2E_ServiceStartContext_System_Collections_Generic_IAsyncEnumerable___0___System_Nullable_System_TimeSpan__System_Nullable_System_TimeSpan__System_Nullable_System_Boolean__"></a>

### `DefineService<TValue>(Func<ServiceStartContext, IAsyncEnumerable<TValue>>, TimeSpan?, TimeSpan?, bool?)`


```csharp
public static Service DefineService<TValue>(Func<ServiceStartContext, IAsyncEnumerable<TValue>> start, TimeSpan? startupTimeout = null, TimeSpan? shutdownTimeout = null, bool? autoStart = null) where TValue : class
```


Defines a service (upstream's `defineService`). `start` is an async iterator: the code before its
`yield return` starts the dependency, the yielded object is the service value the config and the tests receive, and the code after
it (a `finally` block) stops it. Yield exactly once.

**Type parameters**

| Name | Description |
| --- | --- |
| `TValue` |  |

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `start` | [Func&lt;ServiceStartContext, IAsyncEnumerable&lt;TValue&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-2) | The async iterator. |
| `startupTimeout` | [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan) | How long it gets to yield (default 60 seconds). |
| `shutdownTimeout` | [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan) | How long the code after the yield gets to finish (default 10 seconds). |
| `autoStart` | [bool?](https://learn.microsoft.com/dotnet/api/system.boolean) | Whether the service starts on its own (default `true`); `false` means the service starts only for the targets that list its name in `needs`. |

**Returns:** [Service](/api/E2E/Service/)
