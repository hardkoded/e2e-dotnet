---
title: "E2EHost<TFixtures>"
description: "A host on an engine that contributes fixtures: its sessions are E2ESession<T>. Upstream's E2EHost<Fixtures> (run/open-session.ts), which openHost returns for..."
editUrl: false
prev: false
next: false
sidebar:
  label: "E2EHost<TFixtures>"
  hidden: true
---

<a id="E2E_E2EHost_1"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed class E2EHost<TFixtures> : IAsyncDisposable where TFixtures : class
```


A host on an engine that contributes fixtures: its sessions are `E2ESession&lt;T&gt;`. Upstream's `E2EHost<Fixtures>`
(`run/open-session.ts`), which `openHost` returns for an engine handle that declares fixtures.

**Type parameters**

| Name | Description |
| --- | --- |
| `TFixtures` | What the engine contributes, as `IEngine&lt;T&gt;` declares. |

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IAsyncDisposable](https://learn.microsoft.com/dotnet/api/system.iasyncdisposable)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Run/OpenSession.cs)

## Properties

<a id="E2E_E2EHost_1_RunId_"></a>
<a id="E2E_E2EHost_1_RunId"></a>

### RunId


```csharp
public string RunId { get; }
```


The id of the run the host belongs to; the same as its sessions'. Upstream's `runId`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_E2EHost_1_Target_"></a>
<a id="E2E_E2EHost_1_Target"></a>

### Target


```csharp
public string Target { get; }
```


The name of the target the host opened. Upstream's `target`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

## Methods

<a id="E2E_E2EHost_1_CloseAsync_"></a>
<a id="E2E_E2EHost_1_CloseAsync"></a>

### CloseAsync()


```csharp
public Task<IReadOnlyList<Exception>> CloseAsync()
```


Cancels or ends a pending or active session, then disposes the worker and releases resources, once. A second call returns what the first did.
Upstream's `close`, which returns `SerializedError[]`: see [CloseAsync()](/api/E2E/E2ESession/#E2E_E2ESession_CloseAsync).

**Returns:** [Task&lt;IReadOnlyList&lt;Exception&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_E2EHost_1_DisposeAsync_"></a>
<a id="E2E_E2EHost_1_DisposeAsync"></a>

### DisposeAsync()


```csharp
public ValueTask DisposeAsync()
```


Performs application-defined tasks associated with freeing, releasing, or
resetting unmanaged resources asynchronously.

**Returns:** [ValueTask](https://learn.microsoft.com/dotnet/api/system.threading.tasks.valuetask) — A task that represents the asynchronous dispose operation.

<a id="E2E_E2EHost_1_OpenAsync_"></a>
<a id="E2E_E2EHost_1_OpenAsync_E2E_Engine_IEngine__0__E2E_OpenHostOptions_System_Threading_CancellationToken_"></a>

### `OpenAsync(IEngine<TFixtures>, OpenHostOptions?, CancellationToken)`


```csharp
public static Task<E2EHost<TFixtures>> OpenAsync(IEngine<TFixtures> engine, OpenHostOptions? options = null, CancellationToken cancellationToken = default)
```


Opens a host that runs `engine` on the selected target, as `OpenAsync`. Its
[EngineFactory](/api/E2E/OpenHostOptions/#E2E_OpenHostOptions_EngineFactory) must be unset: the engine is the one given.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `engine` | `IEngine&lt;TFixtures&gt;` |  |
| `options` | [OpenHostOptions](/api/E2E/OpenHostOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;E2EHost&lt;TFixtures&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_E2EHost_1_OpenSessionAsync_"></a>
<a id="E2E_E2EHost_1_OpenSessionAsync_E2E_OpenSessionOptions_System_Threading_CancellationToken_"></a>

### OpenSessionAsync(OpenSessionOptions, CancellationToken)


```csharp
public Task<E2ESession<TFixtures>> OpenSessionAsync(OpenSessionOptions options, CancellationToken cancellationToken = default)
```


Opens one isolated session. One opening, live, or closing session per host; open them one after another. Upstream's `openSession`.
The token cancels the opening and, as the session's own, every operation it runs.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [OpenSessionOptions](/api/E2E/OpenSessionOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;E2ESession&lt;TFixtures&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)
