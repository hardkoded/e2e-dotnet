---
title: "ServerContext"
description: "What a server's args or env function receives (upstream's ServerContext, types/services.ts)."
editUrl: false
prev: false
next: false
sidebar:
  label: "ServerContext"
  hidden: true
---

<a id="E2E_ServerContext"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed record ServerContext : IEquatable<ServerContext>
```


What a server's `args` or `env` function receives (upstream's `ServerContext`, `types/services.ts`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;ServerContext&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Config/Server.cs)

## Constructors

<a id="E2E_ServerContext__ctor_"></a>
<a id="E2E_ServerContext__ctor_System_Int32_E2E_ServiceValues_"></a>

### ServerContext(int, ServiceValues)


```csharp
public ServerContext(int Port, ServiceValues Services)
```


What a server's `args` or `env` function receives (upstream's `ServerContext`, `types/services.ts`).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Port` | [int](https://learn.microsoft.com/dotnet/api/system.int32) | The port the server listens on. |
| `Services` | [ServiceValues](/api/E2E/ServiceValues/) | The values of the services in its [Needs](/api/E2E/ServerOptions/#E2E_ServerOptions_Needs), keyed by name. |

## Properties

<a id="E2E_ServerContext_Port_"></a>
<a id="E2E_ServerContext_Port"></a>

### Port


```csharp
public int Port { get; init; }
```


The port the server listens on.

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_ServerContext_Services_"></a>
<a id="E2E_ServerContext_Services"></a>

### Services


```csharp
public ServiceValues Services { get; init; }
```


The values of the services in its [Needs](/api/E2E/ServerOptions/#E2E_ServerOptions_Needs), keyed by name.

**Value:** [ServiceValues](/api/E2E/ServiceValues/)
