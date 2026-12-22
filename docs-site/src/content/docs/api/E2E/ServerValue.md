---
title: "ServerValue"
description: "The value a Server(ServerOptions) service yields (upstream's ServerValue, types/services.ts)."
editUrl: false
prev: false
next: false
sidebar:
  label: "ServerValue"
  hidden: true
---

<a id="E2E_ServerValue"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed record ServerValue : IEquatable<ServerValue>
```


The value a [Server(ServerOptions)](/api/E2E/Define/#E2E_Define_Server_E2E_ServerOptions_) service yields (upstream's `ServerValue`, `types/services.ts`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;ServerValue&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Config/Server.cs)

## Constructors

<a id="E2E_ServerValue__ctor_"></a>
<a id="E2E_ServerValue__ctor_System_String_System_Int32_"></a>

### ServerValue(string, int)


```csharp
public ServerValue(string Url, int Port)
```


The value a [Server(ServerOptions)](/api/E2E/Define/#E2E_Define_Server_E2E_ServerOptions_) service yields (upstream's `ServerValue`, `types/services.ts`).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Url` | [string](https://learn.microsoft.com/dotnet/api/system.string) | `http://<host>:<port>`, with an IPv6 host in brackets. A host of `0.0.0.0` or `::` is written as `127.0.0.1` or `::1`. |
| `Port` | [int](https://learn.microsoft.com/dotnet/api/system.int32) | The port the server listens on. |

## Properties

<a id="E2E_ServerValue_Port_"></a>
<a id="E2E_ServerValue_Port"></a>

### Port


```csharp
public int Port { get; init; }
```


The port the server listens on.

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_ServerValue_Url_"></a>
<a id="E2E_ServerValue_Url"></a>

### Url


```csharp
public string Url { get; init; }
```


`http://<host>:<port>`, with an IPv6 host in brackets. A host of `0.0.0.0` or `::` is written as `127.0.0.1` or `::1`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
