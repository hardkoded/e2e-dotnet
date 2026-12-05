---
title: "ITransport"
description: "Carries whole protocol messages in both directions. Upstream's Transport."
editUrl: false
prev: false
next: false
sidebar:
  label: "ITransport"
  hidden: true
---

<a id="E2E_Electron_Cdp_ITransport"></a>

Namespace: [E2E.Electron.Cdp](/api/E2E.Electron.Cdp/)


```csharp
public interface ITransport
```


Carries whole protocol messages in both directions. Upstream's `Transport`.

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/Cdp/Connection.cs)

## Methods

<a id="E2E_Electron_Cdp_ITransport_Close_"></a>
<a id="E2E_Electron_Cdp_ITransport_Close"></a>

### Close()


```csharp
void Close()
```


Closes the transport.

<a id="E2E_Electron_Cdp_ITransport_OnClose_"></a>
<a id="E2E_Electron_Cdp_ITransport_OnClose_System_Action_"></a>

### OnClose(Action)


```csharp
void OnClose(Action handler)
```


Calls `handler` once the transport ends.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `handler` | [Action](https://learn.microsoft.com/dotnet/api/system.action) |  |

<a id="E2E_Electron_Cdp_ITransport_OnMessage_"></a>
<a id="E2E_Electron_Cdp_ITransport_OnMessage_System_Action_System_String__"></a>

### `OnMessage(Action<string>)`


```csharp
void OnMessage(Action<string> handler)
```


Calls `handler` with each message received.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `handler` | [Action&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.action-1) |  |

<a id="E2E_Electron_Cdp_ITransport_Send_"></a>
<a id="E2E_Electron_Cdp_ITransport_Send_System_String_"></a>

### Send(string)


```csharp
void Send(string message)
```


Sends one message.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `message` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
