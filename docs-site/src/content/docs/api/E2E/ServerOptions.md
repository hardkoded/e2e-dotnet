---
title: "ServerOptions"
description: "Options of Server(ServerOptions) (upstream's ServerOptions, types/services.ts): a process the runner spawns, never through a shell, and the URL it polls unti..."
editUrl: false
prev: false
next: false
sidebar:
  label: "ServerOptions"
  hidden: true
---

<a id="E2E_ServerOptions"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed class ServerOptions
```


Options of [Server(ServerOptions)](/api/E2E/Define/#E2E_Define_Server_E2E_ServerOptions_) (upstream's `ServerOptions`, `types/services.ts`): a process the runner spawns, never through
a shell, and the URL it polls until the process is ready. Without [Port](#E2E_ServerOptions_Port), [ArgsFunction](#E2E_ServerOptions_ArgsFunction) or [EnvFunction](#E2E_ServerOptions_EnvFunction)
has to pass the picked port to the process.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Config/Server.cs)

## Properties

<a id="E2E_ServerOptions_Args_"></a>
<a id="E2E_ServerOptions_Args"></a>

### Args


```csharp
public IReadOnlyList<string>? Args { get; init; }
```


Its arguments, passed one by one and as written. Not with [ArgsFunction](#E2E_ServerOptions_ArgsFunction).

**Value:** [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_ServerOptions_ArgsFunction_"></a>
<a id="E2E_ServerOptions_ArgsFunction"></a>

### ArgsFunction


```csharp
public ServerArgsFunction? ArgsFunction { get; init; }
```


Its arguments as a function of the port and the needed services. .NET-only name: upstream's `args` takes an array or a function, and
C# has no union type.

**Value:** [ServerArgsFunction](/api/E2E/ServerArgsFunction/)

<a id="E2E_ServerOptions_AutoStart_"></a>
<a id="E2E_ServerOptions_AutoStart"></a>

### AutoStart


```csharp
public bool? AutoStart { get; init; }
```


Whether every run starts the server; default `true`. See [AutoStart](/api/E2E/Service/#E2E_Service_AutoStart).

**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_ServerOptions_Cwd_"></a>
<a id="E2E_ServerOptions_Cwd"></a>

### Cwd


```csharp
public string? Cwd { get; init; }
```


The working directory, relative to the project root. Unset, that directory.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_ServerOptions_Env_"></a>
<a id="E2E_ServerOptions_Env"></a>

### Env


```csharp
public IReadOnlyDictionary<string, string?>? Env { get; init; }
```


Variables the process gets, on top of [InheritEnv](#E2E_ServerOptions_InheritEnv). Not with [EnvFunction](#E2E_ServerOptions_EnvFunction).

**Value:** [IReadOnlyDictionary&lt;string, string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

<a id="E2E_ServerOptions_EnvFunction_"></a>
<a id="E2E_ServerOptions_EnvFunction"></a>

### EnvFunction


```csharp
public ServerEnvFunction? EnvFunction { get; init; }
```


The variables as a function of the port and the needed services. .NET-only name, as [ArgsFunction](#E2E_ServerOptions_ArgsFunction).

**Value:** [ServerEnvFunction](/api/E2E/ServerEnvFunction/)

<a id="E2E_ServerOptions_Executable_"></a>
<a id="E2E_ServerOptions_Executable"></a>

### Executable


```csharp
public required string Executable { get; init; }
```


The program to start, resolved with `PATH`. Required.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_ServerOptions_Host_"></a>
<a id="E2E_ServerOptions_Host"></a>

### Host


```csharp
public string Host { get; init; }
```


The host or interface the server listens on; default `127.0.0.1`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_ServerOptions_InheritEnv_"></a>
<a id="E2E_ServerOptions_InheritEnv"></a>

### InheritEnv


```csharp
public IReadOnlyList<string>? InheritEnv { get; init; }
```


Variable names, or prefixes ending in `*`, copied from [Env](/api/E2E/ServiceStartContext/#E2E_ServiceStartContext_Env): the environment of this process.

**Value:** [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_ServerOptions_Log_"></a>
<a id="E2E_ServerOptions_Log"></a>

### Log


```csharp
public string? Log { get; init; }
```


A file inside the project root that takes the output of the process, appended to.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_ServerOptions_Needs_"></a>
<a id="E2E_ServerOptions_Needs"></a>

### Needs


```csharp
public IReadOnlyDictionary<string, Service>? Needs { get; init; }
```


The services this server uses, keyed by their names in `services`. See [Needs](/api/E2E/Service/#E2E_Service_Needs).

**Value:** [IReadOnlyDictionary&lt;string, Service&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)

<a id="E2E_ServerOptions_Port_"></a>
<a id="E2E_ServerOptions_Port"></a>

### Port


```csharp
public int? Port { get; init; }
```


A fixed port, 1 through 65535. Unset, each run picks a free one on [Host](#E2E_ServerOptions_Host).

**Value:** [int?](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_ServerOptions_ReadyPath_"></a>
<a id="E2E_ServerOptions_ReadyPath"></a>

### ReadyPath


```csharp
public string ReadyPath { get; init; }
```


The path polled on the server's URL until it answers 200 through 499; default `/`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_ServerOptions_ReuseExisting_"></a>
<a id="E2E_ServerOptions_ReuseExisting"></a>

### ReuseExisting


```csharp
public bool? ReuseExisting { get; init; }
```


Attach to a process that already answers instead of failing. Needs a fixed [Port](#E2E_ServerOptions_Port). Ignored in CI.

**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_ServerOptions_ShutdownTimeout_"></a>
<a id="E2E_ServerOptions_ShutdownTimeout"></a>

### ShutdownTimeout


```csharp
public TimeSpan? ShutdownTimeout { get; init; }
```


How long the process has to stop before it is killed; 10 seconds when unset.

**Value:** [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan)

<a id="E2E_ServerOptions_StartupTimeout_"></a>
<a id="E2E_ServerOptions_StartupTimeout"></a>

### StartupTimeout


```csharp
public TimeSpan? StartupTimeout { get; init; }
```


How long the `args` and `env` functions get together, and then the readiness probe; 60 seconds each when unset.

**Value:** [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan)
