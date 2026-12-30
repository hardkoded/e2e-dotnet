---
title: "ContextOptions"
description: "What LaunchAsync takes: the inputs that vary between clients of a prepared engine. Upstream's ContextOptions (types/context.ts)."
editUrl: false
prev: false
next: false
sidebar:
  label: "ContextOptions"
  hidden: true
---

<a id="E2E_ContextOptions"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed record ContextOptions : IEquatable<ContextOptions>
```


What `LaunchAsync` takes: the inputs that vary between clients of a prepared engine.
Upstream's `ContextOptions` (`types/context.ts`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;ContextOptions&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Run/Context.cs)

## Properties

<a id="E2E_ContextOptions_Name_"></a>
<a id="E2E_ContextOptions_Name"></a>

### Name


```csharp
public string? Name { get; init; }
```


What scopes the context's replay recordings: 1 through 64 ASCII letters, digits, `_`, `-`, or `.`, with at least one
character other than `.`. Left out, the context shares the first context's recordings.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_ContextOptions_Overrides_"></a>
<a id="E2E_ContextOptions_Overrides"></a>

### Overrides


```csharp
public object? Overrides { get; init; }
```


Engine-specific settings for this client alone, as upstream's `overrides`: on a device target,
`MobileLaunchOptions.Device` selects one local device for it. Null uses the engine defaults.

**Value:** [object](https://learn.microsoft.com/dotnet/api/system.object)

<a id="E2E_ContextOptions_Signal_"></a>
<a id="E2E_ContextOptions_Signal"></a>

### Signal


```csharp
public CancellationToken? Signal { get; init; }
```


Cancels opening the context and every operation on it. Upstream's `signal`, whose `AbortSignal` a [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) stands for.

**Value:** [CancellationToken?](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken)

<a id="E2E_ContextOptions_Storage_"></a>
<a id="E2E_ContextOptions_Storage"></a>

### Storage


```csharp
public Blob? Storage { get; init; }
```


Storage the context starts from, restored into it when it opens: the bytes a capture returned, as a [Blob](/api/E2E.Engine/Blob/).
The bytes hold credentials in plaintext: keep them out of logs and version control.
Upstream's `storage`, whose `Blob` the port's [Blob](/api/E2E.Engine/Blob/) stands for.

**Value:** [Blob](/api/E2E.Engine/Blob/)
