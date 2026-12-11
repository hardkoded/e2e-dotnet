---
title: "EngineWorker"
description: "One worker or host scope, as Start returns it (upstream's EngineWorker)."
editUrl: false
prev: false
next: false
sidebar:
  label: "EngineWorker"
  hidden: true
---

<a id="E2E_Engine_EngineWorker"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record EngineWorker : IEquatable<EngineWorker>
```


One worker or host scope, as `Start` returns it (upstream's `EngineWorker`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;EngineWorker&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/EngineSessionHandle.cs)

## Properties

<a id="E2E_Engine_EngineWorker_Dispose_"></a>
<a id="E2E_Engine_EngineWorker_Dispose"></a>

### Dispose


```csharp
public required Func<EngineDisposeOptions, Task> Dispose { get; init; }
```


Releases what the worker holds, when the worker or host ends.

**Value:** [Func&lt;EngineDisposeOptions, Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-2)

<a id="E2E_Engine_EngineWorker_Open_"></a>
<a id="E2E_Engine_EngineWorker_Open"></a>

### Open


```csharp
public required Func<EngineOpenOptions, Task<EngineSessionHandle>> Open { get; init; }
```


Opens one isolated client handle (a browser context, an app instance) with cookies, storage, and app data of its own, running beside any other
this worker has open. Core opens one per attempt and one per `context.create()`, and disposes each when its context ends. Throw
`UNSUPPORTED_CAPABILITY` when there is no room for another.

**Value:** [Func&lt;EngineOpenOptions, Task&lt;EngineSessionHandle&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-2)
