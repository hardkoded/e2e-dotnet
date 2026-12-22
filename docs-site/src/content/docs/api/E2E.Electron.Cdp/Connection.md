---
title: "Connection"
description: "One connection. Sessions are flat (Target.attachToTarget with flatten: true): every target's traffic shares the transport and is routed by its session id. Up..."
editUrl: false
prev: false
next: false
sidebar:
  label: "Connection"
  hidden: true
---

<a id="E2E_Electron_Cdp_Connection"></a>

Namespace: [E2E.Electron.Cdp](/api/E2E.Electron.Cdp/)


```csharp
public sealed class Connection
```


One connection. Sessions are flat (`Target.attachToTarget` with `flatten: true`): every target's traffic shares the
transport and is routed by its session id. Upstream's `Connection`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/Cdp/Connection.cs)

## Constructors

<a id="E2E_Electron_Cdp_Connection__ctor_"></a>
<a id="E2E_Electron_Cdp_Connection__ctor_E2E_Electron_Cdp_ITransport_"></a>

### Connection(ITransport)


```csharp
public Connection(ITransport transport)
```


Creates a connection over `transport`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `transport` | [ITransport](/api/E2E.Electron.Cdp/ITransport/) |  |

## Properties

<a id="E2E_Electron_Cdp_Connection_Root_"></a>
<a id="E2E_Electron_Cdp_Connection_Root"></a>

### Root


```csharp
public Session Root { get; }
```


The session of the endpoint itself: the browser, or a Node process.

**Value:** [Session](/api/E2E.Electron.Cdp/Session/)

## Methods

<a id="E2E_Electron_Cdp_Connection_Close_"></a>
<a id="E2E_Electron_Cdp_Connection_Close"></a>

### Close()


```csharp
public void Close()
```


Closes the transport; every pending command fails.

<a id="E2E_Electron_Cdp_Connection_OnClose_"></a>
<a id="E2E_Electron_Cdp_Connection_OnClose_System_Action_"></a>

### OnClose(Action)


```csharp
public Action OnClose(Action handler)
```


Runs `handler` when the connection closes, once. Upstream's `onClose`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `handler` | [Action](https://learn.microsoft.com/dotnet/api/system.action) | What to run on the close. |

**Returns:** [Action](https://learn.microsoft.com/dotnet/api/system.action) — A remover: it removes the handler from the close handlers (upstream's `Set` semantics). A connection that already
    closed runs the handler now and returns a no-op remover.

<a id="E2E_Electron_Cdp_Connection_SendAsync_"></a>
<a id="E2E_Electron_Cdp_Connection_SendAsync_System_String_System_Object_E2E_Electron_Cdp_Session_"></a>

### SendAsync(string, object?, Session)


```csharp
public Task<JsonElement> SendAsync(string method, object? parameters, Session session)
```


Sends a command over `session` (the endpoint itself has an empty id).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `method` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `parameters` | [object](https://learn.microsoft.com/dotnet/api/system.object) |  |
| `session` | [Session](/api/E2E.Electron.Cdp/Session/) |  |

**Returns:** [Task&lt;JsonElement&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Electron_Cdp_Connection_Session_"></a>
<a id="E2E_Electron_Cdp_Connection_Session_System_String_"></a>

### Session(string)


```csharp
public Session Session(string sessionId)
```


The session of an attached target, by the id `Target.attachToTarget` answered with.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `sessionId` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [Session](/api/E2E.Electron.Cdp/Session/)
