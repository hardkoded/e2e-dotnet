---
title: "EngineSessionFactory"
description: "Upstream's createEngineSession (engine/session.ts): the engine-to-session adapter. One adapter per attempt satisfies ITargetSession over the engine contract,..."
editUrl: false
prev: false
next: false
sidebar:
  label: "EngineSessionFactory"
  hidden: true
---

<a id="E2E_Engine_EngineSessionFactory"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public static class EngineSessionFactory
```


Upstream's `createEngineSession` (`engine/session.ts`): the engine-to-session adapter. One adapter per attempt satisfies
[ITargetSession](/api/E2E.Engine/ITargetSession/) over the engine contract, and is the single seam every engine call crosses. A capability the engine does not
declare fails loud with `UNSUPPORTED_CAPABILITY` at the moment of use, a `press` key outside the grammar fails with
`INVALID_ARGUMENT` before any engine sees it, and anything an engine throws that is not an `EngineException` is normalized to a
non-retryable `ENGINE_FAILURE`. .NET-only holder name: C# has no free functions, and `EngineSessions` is the worker class of `run/engine-sessions.ts`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/Session.cs)

## Fields

<a id="E2E_Engine_EngineSessionFactory_LateHandleDisposeTimeout"></a>

### LateHandleDisposeTimeout


```csharp
public static readonly TimeSpan LateHandleDisposeTimeout
```


How long a handle that opened after its session closed gets to dispose. Upstream's `LATE_HANDLE_DISPOSE_MS`.

**Value:** [TimeSpan](https://learn.microsoft.com/dotnet/api/system.timespan)

<a id="E2E_Engine_EngineSessionFactory_MaxLocatedRefs"></a>

### MaxLocatedRefs


```csharp
public const int MaxLocatedRefs = 2048
```


Located nodes are pruned oldest-first past this bound, so the map cannot grow unboundedly.

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

## Methods

<a id="E2E_Engine_EngineSessionFactory_CreateEngineSession_"></a>
<a id="E2E_Engine_EngineSessionFactory_CreateEngineSession_E2E_Engine_EngineSessionOptions_"></a>

### CreateEngineSession(EngineSessionOptions)


```csharp
public static ITargetSession CreateEngineSession(EngineSessionOptions options)
```


Builds one session over an engine. Revisions are minted per adapter, so refs can never leak across attempts.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [EngineSessionOptions](/api/E2E.Engine/EngineSessionOptions/) |  |

**Returns:** [ITargetSession](/api/E2E.Engine/ITargetSession/)

<a id="E2E_Engine_EngineSessionFactory_OpenHandleAsync_"></a>
<a id="E2E_Engine_EngineSessionFactory_OpenHandleAsync_E2E_Engine_EngineWorker_System_String_E2E_Engine_EngineOpenOptions_"></a>

### OpenHandleAsync(EngineWorker, string, EngineOpenOptions)


```csharp
public static Task<EngineSessionHandle> OpenHandleAsync(EngineWorker worker, string engineName, EngineOpenOptions options)
```


Opens one handle on `worker` and holds it to the contract before anything keeps it. A throw that is not an
[E2EException](/api/E2E/E2EException/) is a non-retryable `ENGINE_FAILURE`; a handle without `Dispose`, or one that declares half a capability
([HandleShapeProblem(EngineSessionHandle)](/api/E2E.Engine/EngineResults/#E2E_Engine_EngineResults_HandleShapeProblem_E2E_Engine_EngineSessionHandle_)), is `ENGINE_FAILURE` too, and a handle with a dispose is disposed first. Upstream's
`HandleSession.open`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `worker` | [EngineWorker](/api/E2E.Engine/EngineWorker/) |  |
| `engineName` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `options` | [EngineOpenOptions](/api/E2E.Engine/EngineOpenOptions/) |  |

**Returns:** [Task&lt;EngineSessionHandle&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)
