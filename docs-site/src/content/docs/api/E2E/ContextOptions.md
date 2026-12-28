---
title: "ContextOptions"
description: "What CreateAsync(ContextOptions) takes. Upstream's ContextOptions (types.ts)."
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


What [CreateAsync(ContextOptions)](/api/E2E/Context/#E2E_Context_CreateAsync_E2E_ContextOptions_) takes. Upstream's `ContextOptions` (`types.ts`).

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


What scopes the context's replay recordings, and what a context a test makes is called in the test's report: 1 through 64 ASCII letters, numbers,
`_`, `-`, or `.`; never `default` or `video`, in any letter case. On a `launch()` context, left out, the context shares
the first context's recordings. In a test, left out, the context is called `context-1`, `context-2`, and so on, skipping names the test already used;
a name is unique among the test's open contexts by more than case. A context that fails to open frees its name, unless its session had already
opened: then the name stays taken for the rest of the test.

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

<a id="E2E_ContextOptions_Session_"></a>
<a id="E2E_ContextOptions_Session"></a>

### Session


```csharp
public string? Session { get; init; }
```


The name of a saved session the context starts from: one a setup test saves, and the test lists in its sessions.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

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
The bytes hold credentials in plaintext: keep them out of logs and version control. Never with [Session](#E2E_ContextOptions_Session).
Upstream's `storage`, whose `Blob` the port's [Blob](/api/E2E.Engine/Blob/) stands for.

**Value:** [Blob](/api/E2E.Engine/Blob/)

<a id="E2E_ContextOptions_Target_"></a>
<a id="E2E_ContextOptions_Target"></a>

### Target


```csharp
public string? Target { get; init; }
```


The configured target the context opens on (upstream's `launch()` `target` option): left out, the test's own target.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
