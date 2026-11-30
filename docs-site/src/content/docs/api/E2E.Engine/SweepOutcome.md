---
title: "SweepOutcome"
description: "What ReleaseEachAsync did with the leases a provider's sweep found (upstream SweepOutcome)."
editUrl: false
prev: false
next: false
sidebar:
  label: "SweepOutcome"
  hidden: true
---

<a id="E2E_Engine_SweepOutcome"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record SweepOutcome : IEquatable<SweepOutcome>
```


What `ReleaseEachAsync` did with the leases a provider's sweep found (upstream `SweepOutcome`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;SweepOutcome&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/Sweep.cs)

## Properties

<a id="E2E_Engine_SweepOutcome_Failed_"></a>
<a id="E2E_Engine_SweepOutcome_Failed"></a>

### Failed


```csharp
public required IReadOnlyList<SweepFailure> Failed { get; init; }
```


The leases whose release failed, in the order found, each with its error's message.

**Value:** [IReadOnlyList&lt;SweepFailure&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Engine_SweepOutcome_Released_"></a>
<a id="E2E_Engine_SweepOutcome_Released"></a>

### Released


```csharp
public required IReadOnlyList<string> Released { get; init; }
```


The leases the service still had open and released, in the order found.

**Value:** [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)
