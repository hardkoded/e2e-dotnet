---
title: "Transports"
description: "The transports: pipeTransport of upstream's dom/src/cdp/connection.ts here, webSocketTransport of electron/src/cdp/websocket.ts in WebSocket.cs. .NET-only ho..."
editUrl: false
prev: false
next: false
sidebar:
  label: "Transports"
  hidden: true
---

<a id="E2E_Electron_Cdp_Transports"></a>

Namespace: [E2E.Electron.Cdp](/api/E2E.Electron.Cdp/)


```csharp
public static class Transports
```


The transports: `pipeTransport` of upstream's `dom/src/cdp/connection.ts` here, `webSocketTransport` of
`electron/src/cdp/websocket.ts` in `WebSocket.cs`. .NET-only holder name: C# has no free functions. Commands and events are untyped JSON, since there is no `devtools-protocol` typing package.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/Cdp/WebSocket.cs)

## Methods

<a id="E2E_Electron_Cdp_Transports_PipeTransport_"></a>
<a id="E2E_Electron_Cdp_Transports_PipeTransport_System_IO_Stream_System_IO_Stream_"></a>

### PipeTransport(Stream, Stream)


```csharp
public static ITransport PipeTransport(Stream write, Stream read)
```


The pipe a browser started with `--remote-debugging-pipe` reads commands from (its fd 3) and writes to (its fd 4): JSON
messages, each ended by a NUL byte. No port is opened, so no other process can connect. Upstream's `pipeTransport`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `write` | [Stream](https://learn.microsoft.com/dotnet/api/system.io.stream) |  |
| `read` | [Stream](https://learn.microsoft.com/dotnet/api/system.io.stream) |  |

**Returns:** [ITransport](/api/E2E.Electron.Cdp/ITransport/)

<a id="E2E_Electron_Cdp_Transports_WebSocketTransportAsync_"></a>
<a id="E2E_Electron_Cdp_Transports_WebSocketTransportAsync_System_Uri_System_TimeSpan_System_Threading_CancellationToken_"></a>

### WebSocketTransportAsync(Uri, TimeSpan, CancellationToken)


```csharp
public static Task<ITransport> WebSocketTransportAsync(Uri url, TimeSpan timeout, CancellationToken cancellationToken = default)
```


A WebSocket endpoint, such as the one a Node inspector listens on; throws when it cannot be reached within
`timeout`. Upstream's `webSocketTransport`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `url` | [Uri](https://learn.microsoft.com/dotnet/api/system.uri) |  |
| `timeout` | [TimeSpan](https://learn.microsoft.com/dotnet/api/system.timespan) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;ITransport&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)
