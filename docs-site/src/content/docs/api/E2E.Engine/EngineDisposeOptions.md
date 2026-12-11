---
title: "EngineDisposeOptions"
description: "Handed to every dispose of the contract (upstream's EngineDisposeOptions, engine/index.ts)."
editUrl: false
prev: false
next: false
sidebar:
  label: "EngineDisposeOptions"
  hidden: true
---

<a id="E2E_Engine_EngineDisposeOptions"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record EngineDisposeOptions : IEquatable<EngineDisposeOptions>
```


Handed to every `dispose` of the contract (upstream's `EngineDisposeOptions`, `engine/index.ts`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;EngineDisposeOptions&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/EngineSessionHandle.cs)

## Properties

<a id="E2E_Engine_EngineDisposeOptions_ReuseSignal_"></a>
<a id="E2E_Engine_EngineDisposeOptions_ReuseSignal"></a>

### ReuseSignal


```csharp
public CancellationToken? ReuseSignal { get; init; }
```


Given when a worker is recycled for a replacement that takes over the same worker data (a leased cloud device). While it is live, close
local connections and keep what the replacement resumes; missing or canceled, clean up for good. It cancels when the permission is revoked,
so watch it until the dispose settles. It never cancels the cleanup itself, which [Signal](#E2E_Engine_EngineDisposeOptions_Signal) bounds. Upstream's `reuseSignal`.

**Value:** [CancellationToken?](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken)

<a id="E2E_Engine_EngineDisposeOptions_Signal_"></a>
<a id="E2E_Engine_EngineDisposeOptions_Signal"></a>

### Signal


```csharp
public CancellationToken Signal { get; init; }
```


Aborts on cleanup timeout or a second Ctrl+C. Upstream's `signal`.

**Value:** [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken)

<a id="E2E_Engine_EngineDisposeOptions_Timeout_"></a>
<a id="E2E_Engine_EngineDisposeOptions_Timeout"></a>

### Timeout


```csharp
public TimeSpan? Timeout { get; init; }
```


The cleanup budget left when the dispose starts: when [Signal](#E2E_Engine_EngineDisposeOptions_Signal) aborts at the latest, short of a second Ctrl+C. Core always
gives it; a caller with no budget of its own may leave it out. Upstream's `timeoutMs`.

**Value:** [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan)
