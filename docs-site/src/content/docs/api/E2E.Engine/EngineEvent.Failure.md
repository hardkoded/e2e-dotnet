---
title: "EngineEvent.Failure"
description: "A failure on a path no step awaited (a throwing route or dialog handler, an unhandled native dialog). The attempt fails with the first one, as a step would;..."
editUrl: false
prev: false
next: false
sidebar:
  label: "EngineEvent.Failure"
  hidden: true
---

<a id="E2E_Engine_EngineEvent_Failure"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record EngineEvent.Failure : EngineEvent, IEquatable<EngineEvent>, IEquatable<EngineEvent.Failure>
```


A failure on a path no step awaited (a throwing route or dialog handler, an unhandled native dialog). The attempt fails with the first
one, as a step would; an error already classified keeps its code. Upstream's `{ type: 'error' }`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [EngineEvent](/api/E2E.Engine/EngineEvent/)

**Implements:** [IEquatable&lt;EngineEvent&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [IEquatable&lt;EngineEvent.Failure&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/EngineEvent.cs)

## Constructors

<a id="E2E_Engine_EngineEvent_Failure__ctor_"></a>
<a id="E2E_Engine_EngineEvent_Failure__ctor_System_Exception_"></a>

### Failure(Exception)


```csharp
public Failure(Exception Cause)
```


A failure on a path no step awaited (a throwing route or dialog handler, an unhandled native dialog). The attempt fails with the first
one, as a step would; an error already classified keeps its code. Upstream's `{ type: 'error' }`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Cause` | [Exception](https://learn.microsoft.com/dotnet/api/system.exception) | The failure. |

## Properties

<a id="E2E_Engine_EngineEvent_Failure_Cause_"></a>
<a id="E2E_Engine_EngineEvent_Failure_Cause"></a>

### Cause


```csharp
public Exception Cause { get; init; }
```


The failure.

**Value:** [Exception](https://learn.microsoft.com/dotnet/api/system.exception)
