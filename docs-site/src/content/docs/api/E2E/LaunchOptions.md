---
title: "LaunchOptions"
description: "What LaunchAsync is given. Upstream's LaunchOptions (core/launch.ts)."
editUrl: false
prev: false
next: false
sidebar:
  label: "LaunchOptions"
  hidden: true
---

<a id="E2E_LaunchOptions"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed record LaunchOptions : PrepareOptions, IEquatable<PrepareOptions>, IEquatable<LaunchOptions>
```


What `LaunchAsync` is given. Upstream's `LaunchOptions` (`core/launch.ts`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [PrepareOptions](/api/E2E/PrepareOptions/)

**Implements:** [IEquatable&lt;PrepareOptions&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [IEquatable&lt;LaunchOptions&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Core/Launch.cs)

## Properties

<a id="E2E_LaunchOptions_Overrides_"></a>
<a id="E2E_LaunchOptions_Overrides"></a>

### Overrides


```csharp
public object? Overrides { get; init; }
```


Engine-specific settings for this client alone, as upstream's `overrides`: on a device target,
`MobileLaunchOptions.Device` selects one local device for it. Null uses the engine defaults.

**Value:** [object](https://learn.microsoft.com/dotnet/api/system.object)

<a id="E2E_LaunchOptions_Signal_"></a>
<a id="E2E_LaunchOptions_Signal"></a>

### Signal


```csharp
public CancellationToken Signal { get; init; }
```


Cancels opening and operations on every context. Close each open context even after cancelling. Upstream's `signal`, whose `AbortSignal` a [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) stands for.

**Value:** [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken)

<a id="E2E_LaunchOptions_Storage_"></a>
<a id="E2E_LaunchOptions_Storage"></a>

### Storage


```csharp
public Blob? Storage { get; init; }
```


Storage `context.storage.get()` read on a context of the same engine and app, restored into the first context.

**Value:** [Blob](/api/E2E.Engine/Blob/)
