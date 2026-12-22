---
title: "AgentDeviceDaemon"
description: "The agent-device daemon the engine talks to, and the checks that fail early with a clear error: Node 22.12 or newer on the path, the pinned agent-device, a d..."
editUrl: false
prev: false
next: false
sidebar:
  label: "AgentDeviceDaemon"
  hidden: true
---

<a id="E2E_Mobile_AgentDeviceDaemon"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public static class AgentDeviceDaemon
```


The agent-device daemon the engine talks to, and the checks that fail early with a clear error: Node 22.12 or
newer on the path, the pinned agent-device, a daemon that speaks the RPC protocol this client was written for.
agent-device is a Node program, so a local daemon needs Node at run time. The daemon is started the way
agent-device's own CLI starts it, by running one cheap command, and it keeps running after that command exits.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/AgentDeviceDaemon.cs)

## Fields

<a id="E2E_Mobile_AgentDeviceDaemon_BinaryVariable"></a>

### BinaryVariable


```csharp
public const string BinaryVariable = "E2E_AGENT_DEVICE_BIN"
```


The environment variable that names a local `agent-device.mjs` to run in place of `npx agent-device`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

## Properties

<a id="E2E_Mobile_AgentDeviceDaemon_DefaultStateDirectory_"></a>
<a id="E2E_Mobile_AgentDeviceDaemon_DefaultStateDirectory"></a>

### DefaultStateDirectory


```csharp
public static string DefaultStateDirectory { get; }
```


Where agent-device keeps its daemon when neither `AGENT_DEVICE_STATE_DIR` nor a connection's
`stateDir` names another: `~/.agent-device`, the same directory agent-device's own CLI uses, so the
port and a session a user opened with `npx agent-device open ... --session qa` share one daemon.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

## Methods

<a id="E2E_Mobile_AgentDeviceDaemon_AttachAsync_"></a>
<a id="E2E_Mobile_AgentDeviceDaemon_AttachAsync_System_String_"></a>

### AttachAsync(string)


```csharp
public static Task<DaemonEndpoint> AttachAsync(string stateDirectory)
```


The local daemon of a state directory when one runs there, and never a new one (upstream's `daemonLifecycle: 'attach'`). Throws
an [AgentDeviceError](/api/E2E.Mobile/AgentDeviceError/) with the `daemon-not-running` reason when none answers.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `stateDirectory` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [Task&lt;DaemonEndpoint&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Mobile_AgentDeviceDaemon_CheckHealthAsync_"></a>
<a id="E2E_Mobile_AgentDeviceDaemon_CheckHealthAsync_E2E_Mobile_DaemonEndpoint_System_Net_Http_HttpClient_System_Threading_CancellationToken_"></a>

### CheckHealthAsync(DaemonEndpoint, HttpClient, CancellationToken)


```csharp
public static Task CheckHealthAsync(DaemonEndpoint endpoint, HttpClient http, CancellationToken cancellationToken)
```


Asks a daemon who it is and checks it is the version and protocol this client speaks. Throws a
[ConfigurationException](/api/E2E/ConfigurationException/) naming the mismatch. An HTTP daemon answers `GET /health`; a socket
daemon has no health route, so this sends the liveness `session_list` request its own client uses.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `endpoint` | [DaemonEndpoint](/api/E2E.Mobile/DaemonEndpoint/) |  |
| `http` | [HttpClient](https://learn.microsoft.com/dotnet/api/system.net.http.httpclient) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Mobile_AgentDeviceDaemon_CheckHealthWithinAsync_"></a>
<a id="E2E_Mobile_AgentDeviceDaemon_CheckHealthWithinAsync_E2E_Mobile_DaemonEndpoint_System_Net_Http_HttpClient_System_TimeSpan_System_Threading_CancellationToken_"></a>

### CheckHealthWithinAsync(DaemonEndpoint, HttpClient, TimeSpan, CancellationToken)


```csharp
public static Task CheckHealthWithinAsync(DaemonEndpoint endpoint, HttpClient http, TimeSpan bound, CancellationToken cancellationToken)
```


`CheckHealthAsync` within `bound`. A daemon that does not answer in time is a
[ConfigurationException](/api/E2E/ConfigurationException/); a cancelled `cancellationToken` stays a cancellation.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `endpoint` | [DaemonEndpoint](/api/E2E.Mobile/DaemonEndpoint/) |  |
| `http` | [HttpClient](https://learn.microsoft.com/dotnet/api/system.net.http.httpclient) |  |
| `bound` | [TimeSpan](https://learn.microsoft.com/dotnet/api/system.timespan) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Mobile_AgentDeviceDaemon_LocalAsync_"></a>
<a id="E2E_Mobile_AgentDeviceDaemon_LocalAsync_System_String_System_Threading_CancellationToken_System_Collections_Generic_IReadOnlyDictionary_System_String_System_String__"></a>

### `LocalAsync(string?, CancellationToken, IReadOnlyDictionary<string, string?>?)`


```csharp
public static Task<DaemonEndpoint> LocalAsync(string? stateDirectory, CancellationToken cancellationToken, IReadOnlyDictionary<string, string?>? environment = null)
```


The local daemon for a state directory: found if one runs there, else started. One start per directory per
process. A provider's own daemon is started with the `environment` it needs and nothing else
from this process (its credentials and its device's address); a daemon already running keeps the one it started with.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `stateDirectory` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |
| `environment` | [IReadOnlyDictionary&lt;string, string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2) |  |

**Returns:** [Task&lt;DaemonEndpoint&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Mobile_AgentDeviceDaemon_ParseNodeVersion_"></a>
<a id="E2E_Mobile_AgentDeviceDaemon_ParseNodeVersion_System_String_"></a>

### ParseNodeVersion(string)


```csharp
public static Version? ParseNodeVersion(string output)
```


The Node version a `node --version` line reports, or null when it names none.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `output` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [Version](https://learn.microsoft.com/dotnet/api/system.version)

<a id="E2E_Mobile_AgentDeviceDaemon_StopAsync_"></a>
<a id="E2E_Mobile_AgentDeviceDaemon_StopAsync_System_String_System_Collections_Generic_IReadOnlyDictionary_System_String_System_String__System_Threading_CancellationToken_"></a>

### `StopAsync(string, IReadOnlyDictionary<string, string?>?, CancellationToken)`


```csharp
public static Task StopAsync(string stateDirectory, IReadOnlyDictionary<string, string?>? environment, CancellationToken cancellationToken)
```


Stops the daemon of a state directory and removes the directory, as `agent-device daemon stop --clean` does,
and forgets it. Throws when the command fails, so a caller can report a daemon left running.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `stateDirectory` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `environment` | [IReadOnlyDictionary&lt;string, string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)
