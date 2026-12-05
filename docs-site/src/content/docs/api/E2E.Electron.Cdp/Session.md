---
title: "Session"
description: "One flat protocol session: the endpoint itself (an empty id) or an attached target. Upstream's Session."
editUrl: false
prev: false
next: false
sidebar:
  label: "Session"
  hidden: true
---

<a id="E2E_Electron_Cdp_Session"></a>

Namespace: [E2E.Electron.Cdp](/api/E2E.Electron.Cdp/)


```csharp
public sealed class Session
```


One flat protocol session: the endpoint itself (an empty id) or an attached target. Upstream's `Session`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/Cdp/Connection.cs)

## Properties

<a id="E2E_Electron_Cdp_Session_Id_"></a>
<a id="E2E_Electron_Cdp_Session_Id"></a>

### Id


```csharp
public string Id { get; }
```


The session id (empty for the endpoint itself).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

## Methods

<a id="E2E_Electron_Cdp_Session_On_"></a>
<a id="E2E_Electron_Cdp_Session_On_System_String_System_Action_System_Text_Json_JsonElement__"></a>

### `On(string, Action<JsonElement>)`


```csharp
public IDisposable On(string eventName, Action<JsonElement> handler)
```


Listens for a protocol event of this session; dispose the result to unsubscribe.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `eventName` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `handler` | [Action&lt;JsonElement&gt;](https://learn.microsoft.com/dotnet/api/system.action-1) |  |

**Returns:** [IDisposable](https://learn.microsoft.com/dotnet/api/system.idisposable)

<a id="E2E_Electron_Cdp_Session_SendAsync_"></a>
<a id="E2E_Electron_Cdp_Session_SendAsync_System_String_System_Object_"></a>

### SendAsync(string, object?)


```csharp
public Task<JsonElement> SendAsync(string method, object? parameters = null)
```


Sends a protocol command; the task fails with a [ProtocolError](/api/E2E.Electron.Cdp/ProtocolError/) when it fails.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `method` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `parameters` | [object](https://learn.microsoft.com/dotnet/api/system.object) |  |

**Returns:** [Task&lt;JsonElement&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)
