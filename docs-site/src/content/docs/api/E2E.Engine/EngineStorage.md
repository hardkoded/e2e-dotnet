---
title: "EngineStorage"
description: "Upstream's EngineStorage: persisted app or browser storage. It is a credential: the harness encrypts it at rest and never logs, reports, or sends it to a mod..."
editUrl: false
prev: false
next: false
sidebar:
  label: "EngineStorage"
  hidden: true
---

<a id="E2E_Engine_EngineStorage"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record EngineStorage : IEquatable<EngineStorage>
```


Upstream's `EngineStorage`: persisted app or browser storage. It is a credential: the harness encrypts it at rest and never logs, reports, or
sends it to a model. An engine must not persist, cache, or log it, or echo it in an error.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;EngineStorage&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/EngineSessionHandle.cs)

## Properties

<a id="E2E_Engine_EngineStorage_Get_"></a>
<a id="E2E_Engine_EngineStorage_Get"></a>

### Get


```csharp
public Func<EngineCall, Task<EngineStorageData>>? Get { get; init; }
```


Reads the handle's persisted storage. Required.

**Value:** [Func&lt;EngineCall, Task&lt;EngineStorageData&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-2)

<a id="E2E_Engine_EngineStorage_Set_"></a>
<a id="E2E_Engine_EngineStorage_Set"></a>

### Set


```csharp
public Func<EngineStorageData, EngineCall, Task>? Set { get; init; }
```


Replaces the handle's whole persisted storage with what [Get](#E2E_Engine_EngineStorage_Get) returned. Never a merge. Required.

**Value:** [Func&lt;EngineStorageData, EngineCall, Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-3)
