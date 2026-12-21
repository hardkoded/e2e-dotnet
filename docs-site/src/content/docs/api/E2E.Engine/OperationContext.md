---
title: "OperationContext"
description: "What an engine call carries about the call itself. Upstream's OperationContext. origin, runId and attemptId are members here: upstream's signal is the Cancel..."
editUrl: false
prev: false
next: false
sidebar:
  label: "OperationContext"
  hidden: true
---

<a id="E2E_Engine_OperationContext"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record OperationContext : IEquatable<OperationContext>
```


What an engine call carries about the call itself. Upstream's `OperationContext`. `origin`, `runId` and `attemptId` are
members here: upstream's `signal` is the [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) every engine call takes, and `timeoutMs` is [Timeout](#E2E_Engine_OperationContext_Timeout) (or the per-call
timeout of a read, such as `ObserveAsync`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;OperationContext&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/OperationContext.cs)

## Constructors

<a id="E2E_Engine_OperationContext__ctor_"></a>
<a id="E2E_Engine_OperationContext__ctor_E2E_Engine_OperationOrigin_"></a>

### OperationContext(OperationOrigin)


```csharp
public OperationContext(OperationOrigin Origin)
```


What an engine call carries about the call itself. Upstream's `OperationContext`. `origin`, `runId` and `attemptId` are
members here: upstream's `signal` is the [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) every engine call takes, and `timeoutMs` is [Timeout](#E2E_Engine_OperationContext_Timeout) (or the per-call
timeout of a read, such as `ObserveAsync`).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Origin` | [OperationOrigin](/api/E2E.Engine/OperationOrigin/) | Who asked. Upstream's `origin`. |

## Fields

<a id="E2E_Engine_OperationContext_FirstScreen"></a>

### FirstScreen


```csharp
public const string FirstScreen = "first"
```


Names the first screen of a session wherever a screen id goes ([Screen](#E2E_Engine_OperationContext_Screen), [EngineScreensSpec](/api/E2E.Engine/EngineScreensSpec/)): the one the app showed
first since the last launch, restart, or reset. A test's `screen` is pinned to it. Once it has closed it stays closed, and a call that
names it fails, until the session has no open screen and opens one again. It shares the namespace of [Id](/api/E2E.Engine/EngineScreen/#E2E_Engine_EngineScreen_Id) and is
never one: no engine may give a screen this id. Upstream's `FIRST_SCREEN`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

## Properties

<a id="E2E_Engine_OperationContext_Agent_"></a>
<a id="E2E_Engine_OperationContext_Agent"></a>

### Agent


```csharp
public static OperationContext Agent { get; }
```


The agent: an engine may wait for the transition to end first.

**Value:** [OperationContext](./)

<a id="E2E_Engine_OperationContext_AttemptId_"></a>
<a id="E2E_Engine_OperationContext_AttemptId"></a>

### AttemptId


```csharp
public string AttemptId { get; init; }
```


The attempt id: the one [AttemptId](/api/E2E.Engine/EngineStartOptions/#E2E_Engine_EngineStartOptions_AttemptId) named at start. Upstream's `attemptId`. Filled in like [RunId](#E2E_Engine_OperationContext_RunId).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_OperationContext_Diagnostic_"></a>
<a id="E2E_Engine_OperationContext_Diagnostic"></a>

### Diagnostic


```csharp
public bool Diagnostic { get; init; }
```


A best-effort read of the harness's own (failure evidence, a held screen, a hint, the attempt's video), which leaves a pending `error`
event for the step or the settle it fails. The engine never sees it. Upstream's `SessionCall.diagnostic`.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Engine_OperationContext_Origin_"></a>
<a id="E2E_Engine_OperationContext_Origin"></a>

### Origin


```csharp
public OperationOrigin Origin { get; init; }
```


Who asked. Upstream's `origin`.

**Value:** [OperationOrigin](/api/E2E.Engine/OperationOrigin/)

<a id="E2E_Engine_OperationContext_RunId_"></a>
<a id="E2E_Engine_OperationContext_RunId"></a>

### RunId


```csharp
public string RunId { get; init; }
```


The run id. Upstream's `runId`. The runtime fills it in before the call reaches the engine; [Test](#E2E_Engine_OperationContext_Test) and [Agent](#E2E_Engine_OperationContext_Agent)
carry none (.NET-only: they are shared values, and the properties are `init` with an empty default so a context built before they existed
still compiles).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_OperationContext_Screen_"></a>
<a id="E2E_Engine_OperationContext_Screen"></a>

### Screen


```csharp
public string? Screen { get; init; }
```


The screen the call reads or acts on: an id [List](/api/E2E.Engine/EngineScreensSpec/#E2E_Engine_EngineScreensSpec_List) gave, or [FirstScreen](#E2E_Engine_OperationContext_FirstScreen). Null, the call goes to
the active screen. Only an engine that declares `screens` receives one. Naming a screen never makes it the active one. A screen that has
closed is `ACTION_FAILED`, never a read of another screen in its place. A call with no screen of its own (a restart, a state capture)
ignores it. Upstream's `screen`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_OperationContext_Signal_"></a>
<a id="E2E_Engine_OperationContext_Signal"></a>

### Signal


```csharp
public CancellationToken Signal { get; init; }
```


The caller's cancellation for the call. Upstream's `signal`: the SPI adapter (`createEngineSession`) reads it, and the port's engine calls
take it as their [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) argument. Default: never cancelled.

**Value:** [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken)

<a id="E2E_Engine_OperationContext_Test_"></a>
<a id="E2E_Engine_OperationContext_Test"></a>

### Test


```csharp
public static OperationContext Test { get; }
```


A test's own step: an engine may act without settling.

**Value:** [OperationContext](./)

<a id="E2E_Engine_OperationContext_Timeout_"></a>
<a id="E2E_Engine_OperationContext_Timeout"></a>

### Timeout


```csharp
public TimeSpan? Timeout { get; init; }
```


The time the engine has for the call, at least 1 ms. Upstream's `timeoutMs`. A web engine uses it as the timeout of the action it
performs; null (a context built by hand) leaves the engine its own action timeout.

**Value:** [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan)

<a id="E2E_Engine_OperationContext_TimeoutSignal_"></a>
<a id="E2E_Engine_OperationContext_TimeoutSignal"></a>

### TimeoutSignal


```csharp
public CancellationToken TimeoutSignal { get; init; }
```


.NET-only: the token that cancels when the call's budget ran out, as opposed to the caller stopping it. Upstream tells the two by the
abort reason of `signal` (`isTimeoutReason`); a [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) carries no reason. The owner of the budget
links [Signal](#E2E_Engine_OperationContext_Signal) to it, so [Signal](#E2E_Engine_OperationContext_Signal) cancels as well. An engine reads a cancelled [Signal](#E2E_Engine_OperationContext_Signal) as
`OPERATION_TIMEOUT` when this one is cancelled too, and as `CANCELLED` otherwise. Default: never cancelled.

**Value:** [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken)

## Methods

<a id="E2E_Engine_OperationContext_DiagnosticCall_"></a>
<a id="E2E_Engine_OperationContext_DiagnosticCall_E2E_Engine_OperationContext_"></a>

### DiagnosticCall(OperationContext)


```csharp
public static OperationContext DiagnosticCall(OperationContext operation)
```


`operation` as a diagnostic read. Upstream's `diagnosticCall` (`engine/surface.ts`).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `operation` | [OperationContext](./) |  |

**Returns:** [OperationContext](./)
