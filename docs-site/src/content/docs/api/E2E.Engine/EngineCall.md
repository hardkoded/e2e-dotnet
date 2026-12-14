---
title: "EngineCall"
description: "What an engine call carries about the call itself, as the contract-v2 handle takes it last (upstream's EngineCall, engine/contract.ts). Where upstream's call..."
editUrl: false
prev: false
next: false
sidebar:
  label: "EngineCall"
  hidden: true
---

<a id="E2E_Engine_EngineCall"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record EngineCall : IEquatable<EngineCall>
```


What an engine call carries about the call itself, as the contract-v2 handle takes it last (upstream's `EngineCall`,
`engine/contract.ts`). Where upstream's call has `signal` and `timeoutMs`, this one has [Signal](#E2E_Engine_EngineCall_Signal) and
[Timeout](#E2E_Engine_EngineCall_Timeout); the [Signal](#E2E_Engine_EngineCall_Signal) also cancels when the budget runs out.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;EngineCall&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/SpiContract.cs)

## Constructors

<a id="E2E_Engine_EngineCall__ctor_"></a>
<a id="E2E_Engine_EngineCall__ctor_System_Threading_CancellationToken_System_TimeSpan_E2E_Engine_OperationOrigin_"></a>

### EngineCall(CancellationToken, TimeSpan, OperationOrigin)


```csharp
public EngineCall(CancellationToken Signal, TimeSpan Timeout, OperationOrigin Origin)
```


What an engine call carries about the call itself, as the contract-v2 handle takes it last (upstream's `EngineCall`,
`engine/contract.ts`). Where upstream's call has `signal` and `timeoutMs`, this one has [Signal](#E2E_Engine_EngineCall_Signal) and
[Timeout](#E2E_Engine_EngineCall_Timeout); the [Signal](#E2E_Engine_EngineCall_Signal) also cancels when the budget runs out.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Signal` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) | Aborts with the caller, and when the call's budget runs out. Upstream's `signal`. |
| `Timeout` | [TimeSpan](https://learn.microsoft.com/dotnet/api/system.timespan) | The time the engine has for the call, at least 1 ms. Upstream's `timeoutMs`. |
| `Origin` | [OperationOrigin](/api/E2E.Engine/OperationOrigin/) | Who asked. Upstream's `origin`. |

## Properties

<a id="E2E_Engine_EngineCall_Origin_"></a>
<a id="E2E_Engine_EngineCall_Origin"></a>

### Origin


```csharp
public OperationOrigin Origin { get; init; }
```


Who asked. Upstream's `origin`.

**Value:** [OperationOrigin](/api/E2E.Engine/OperationOrigin/)

<a id="E2E_Engine_EngineCall_ScreenId_"></a>
<a id="E2E_Engine_EngineCall_ScreenId"></a>

### ScreenId


```csharp
public string? ScreenId { get; init; }
```


The screen the call reads or acts on: an id [List](/api/E2E.Engine/EngineScreens/#E2E_Engine_EngineScreens_List) gave, or [FirstScreen](/api/E2E.Engine/OperationContext/#E2E_Engine_OperationContext_FirstScreen). Null goes to the
focused screen. Upstream's `screenId`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_EngineCall_Signal_"></a>
<a id="E2E_Engine_EngineCall_Signal"></a>

### Signal


```csharp
public CancellationToken Signal { get; init; }
```


Aborts with the caller, and when the call's budget runs out. Upstream's `signal`.

**Value:** [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken)

<a id="E2E_Engine_EngineCall_Timeout_"></a>
<a id="E2E_Engine_EngineCall_Timeout"></a>

### Timeout


```csharp
public TimeSpan Timeout { get; init; }
```


The time the engine has for the call, at least 1 ms. Upstream's `timeoutMs`.

**Value:** [TimeSpan](https://learn.microsoft.com/dotnet/api/system.timespan)

<a id="E2E_Engine_EngineCall_TimeoutSignal_"></a>
<a id="E2E_Engine_EngineCall_TimeoutSignal"></a>

### TimeoutSignal


```csharp
public CancellationToken TimeoutSignal { get; init; }
```


.NET-only: the token that cancels when the call's budget ran out, as opposed to the caller stopping it (see [TimeoutSignal](/api/E2E.Engine/OperationContext/#E2E_Engine_OperationContext_TimeoutSignal)).
Upstream tells the two by the abort reason of [Signal](#E2E_Engine_EngineCall_Signal); a [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) carries none.

**Value:** [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken)
