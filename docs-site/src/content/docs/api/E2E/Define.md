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

## Methods

<a id="E2E_Define_DefineService_"></a>
<a id="E2E_Define_DefineService__1_System_Func_E2E_ServiceStartContext_System_Collections_Generic_IAsyncEnumerable___0___System_Nullable_System_TimeSpan__System_Nullable_System_TimeSpan__System_Nullable_System_Boolean__System_Collections_Generic_IReadOnlyDictionary_System_String_E2E_Service__"></a>

### `DefineService<TValue>(Func<ServiceStartContext, IAsyncEnumerable<TValue>>, TimeSpan?, TimeSpan?, bool?, IReadOnlyDictionary<string, Service>?)`


```csharp
public static Service DefineService<TValue>(Func<ServiceStartContext, IAsyncEnumerable<TValue>> start, TimeSpan? startupTimeout = null, TimeSpan? shutdownTimeout = null, bool? autoStart = null, IReadOnlyDictionary<string, Service>? needs = null) where TValue : class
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
| `autoStart` | [bool?](https://learn.microsoft.com/dotnet/api/system.boolean) | Whether the service starts on its own (default `true`); `false` means the service starts only for the targets that list its name in `needs`, or when a service that starts needs it. |
| `needs` | [IReadOnlyDictionary&lt;string, Service&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2) | The services this service uses, keyed by the names they have in the config's `services`; each value must be the same object the config has under that name. They start first and stop last, and `start` receives their values. |

**Returns:** [Service](/api/E2E/Service/)

<a id="E2E_Define_Server_"></a>
<a id="E2E_Define_Server_E2E_ServerOptions_"></a>

### Server(ServerOptions)


```csharp
public static Service Server(ServerOptions options)
```


A service that spawns [Executable](/api/E2E/ServerOptions/#E2E_ServerOptions_Executable) on a port, waits until its readiness URL answers 200 through 499, and yields a
[ServerValue](/api/E2E/ServerValue/) (upstream's `server()`, `config/server.ts`). Without a port, each start picks a free one. The targets
that hold the service share one server, and so do runs in one process that hold the same config, targets, and run environment. An unexpected exit is reported
through
[Fail](/api/E2E/ServiceStartContext/#E2E_ServiceStartContext_Fail).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [ServerOptions](/api/E2E/ServerOptions/) |  |

**Returns:** [Service](/api/E2E/Service/)

**Exceptions**

| Type | Condition |
| --- | --- |
| [ConfigurationException](/api/E2E/ConfigurationException/) | `INVALID_CONFIG` for an option that is not valid. |
