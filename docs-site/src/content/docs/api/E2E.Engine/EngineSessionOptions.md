---
title: "EngineSessionOptions"
description: "Upstream's createEngineSession options (engine/session.ts)."
editUrl: false
prev: false
next: false
sidebar:
  label: "EngineSessionOptions"
  hidden: true
---

<a id="E2E_Engine_EngineSessionOptions"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record EngineSessionOptions : IEquatable<EngineSessionOptions>
```


Upstream's `createEngineSession` options (`engine/session.ts`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;EngineSessionOptions&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/Session.cs)

## Properties

<a id="E2E_Engine_EngineSessionOptions_ArtifactsDir_"></a>
<a id="E2E_Engine_EngineSessionOptions_ArtifactsDir"></a>

### ArtifactsDir


```csharp
public string? ArtifactsDir { get; init; }
```


Absolute directory of the attempt's artifacts: the videos an engine hands over as data are written under it.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_EngineSessionOptions_Engine_"></a>
<a id="E2E_Engine_EngineSessionOptions_Engine"></a>

### Engine


```csharp
public EngineSessionHandle? Engine { get; init; }
```


The handle the engine opened, or null for a target that declares none. Upstream's `engine`.

**Value:** [EngineSessionHandle](/api/E2E.Engine/EngineSessionHandle/)

<a id="E2E_Engine_EngineSessionOptions_EngineName_"></a>
<a id="E2E_Engine_EngineSessionOptions_EngineName"></a>

### EngineName


```csharp
public string EngineName { get; init; }
```


The engine's name, for error messages. .NET-only: upstream reads it from the `EngineHandle` it takes, and the port's handle is the opened one.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_EngineSessionOptions_Pending_"></a>
<a id="E2E_Engine_EngineSessionOptions_Pending"></a>

### Pending


```csharp
public PendingErrors? Pending { get; init; }
```


The failures the engine reported as `error` events, which the session's steps and settle throw. .NET-only: upstream builds it inside
`createHandleSession`, where `route` reports to it; the port opens the handle before it builds the session, so the route and the
session share this one.

**Value:** [PendingErrors](/api/E2E.Engine/PendingErrors/)

<a id="E2E_Engine_EngineSessionOptions_Redact_"></a>
<a id="E2E_Engine_EngineSessionOptions_Redact"></a>

### Redact


```csharp
public Func<string, string>? Redact { get; init; }
```


Redacts a caller's label before it names a file, so no secret lands in it; the session's ledger exists only once the session does. Upstream's `redact`.

**Value:** [Func&lt;string, string&gt;](https://learn.microsoft.com/dotnet/api/system.func-2)

<a id="E2E_Engine_EngineSessionOptions_TargetName_"></a>
<a id="E2E_Engine_EngineSessionOptions_TargetName"></a>

### TargetName


```csharp
public required string TargetName { get; init; }
```


The target's name, for error messages.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_EngineSessionOptions_Traced_"></a>
<a id="E2E_Engine_EngineSessionOptions_Traced"></a>

### Traced


```csharp
public bool Traced { get; init; }
```


Whether the attempt keeps a trace; without one, no screen is taken for it.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)
