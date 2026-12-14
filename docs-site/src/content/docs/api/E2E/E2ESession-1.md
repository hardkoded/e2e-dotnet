---
title: "E2ESession<TFixtures>"
description: "A hosted session on an engine that contributes fixtures: Fixtures holds them, such as Gadget on a test engine or Device on a mobile one. Upstream's E2ESessio..."
editUrl: false
prev: false
next: false
sidebar:
  label: "E2ESession<TFixtures>"
  hidden: true
---

<a id="E2E_E2ESession_1"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed class E2ESession<TFixtures> : IAsyncDisposable where TFixtures : class
```


A hosted session on an engine that contributes fixtures: `Fixtures` holds them, such as `Gadget` on a test engine or `Device` on a
mobile one. Upstream's `E2ESession<Fixtures>` (`run/open-session.ts`), whose `fixtures` are the test fixtures intersected with the engine's;
C# has no intersection, so the engine's fixtures are one member and `Session` is the session itself.

**Type parameters**

| Name | Description |
| --- | --- |
| `TFixtures` | What the engine contributes, as `IEngine&lt;T&gt;` declares. |

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IAsyncDisposable](https://learn.microsoft.com/dotnet/api/system.iasyncdisposable)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Run/OpenSession.cs)

## Properties

<a id="E2E_E2ESession_1_Fixtures_"></a>
<a id="E2E_E2ESession_1_Fixtures"></a>

### Fixtures


```csharp
public TFixtures Fixtures { get; }
```


What the engine contributes beside the session's own members.

**Value:** `TFixtures`

<a id="E2E_E2ESession_1_Session_"></a>
<a id="E2E_E2ESession_1_Session"></a>

### Session


```csharp
public E2ESession Session { get; }
```


The hosted session: its screen, app, steps, report, and close.

**Value:** [E2ESession](/api/E2E/E2ESession/)

## Methods

<a id="E2E_E2ESession_1_CloseAsync_"></a>
<a id="E2E_E2ESession_1_CloseAsync"></a>

### CloseAsync()


```csharp
public Task<IReadOnlyList<Exception>> CloseAsync()
```


Ends the session, once, and returns what went wrong: the soft assertion failures (as one `ASSERTION_FAILED`), the steps the test
left running (`STEP_NOT_AWAITED`, whose work is cancelled), and the cleanup failures. A second call returns the same list.
Disposing a session its owner hosts throws them as an [AggregateException](https://learn.microsoft.com/dotnet/api/system.aggregateexception). Upstream's `close()`, which returns
`SerializedError[]`: the port keeps the exceptions, and [Code](/api/E2E/E2EException/#E2E_E2EException_Code) carries the code.

**Returns:** [Task&lt;IReadOnlyList&lt;Exception&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_E2ESession_1_DisposeAsync_"></a>
<a id="E2E_E2ESession_1_DisposeAsync"></a>

### DisposeAsync()


```csharp
public ValueTask DisposeAsync()
```


Performs application-defined tasks associated with freeing, releasing, or
resetting unmanaged resources asynchronously.

**Returns:** [ValueTask](https://learn.microsoft.com/dotnet/api/system.threading.tasks.valuetask) — A task that represents the asynchronous dispose operation.
