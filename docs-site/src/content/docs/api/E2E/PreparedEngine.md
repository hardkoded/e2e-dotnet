---
title: "PreparedEngine"
description: "A process-local owner of one engine runtime that independent clients share: LaunchAsync opens each context on it. Nothing starts before the first launch, and..."
editUrl: false
prev: false
next: false
sidebar:
  label: "PreparedEngine"
  hidden: true
---

<a id="E2E_PreparedEngine"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed class PreparedEngine : IAsyncDisposable
```


A process-local owner of one engine runtime that independent clients share: `LaunchAsync`
opens each context on it. Nothing starts before the first launch, and the runtime stays open between launches, even after all its contexts
close. If it fails to start, dispose of it and prepare another. Upstream's `PreparedEngine` (`core/launch.ts`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IAsyncDisposable](https://learn.microsoft.com/dotnet/api/system.iasyncdisposable)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Core/Launch.cs)

## Methods

<a id="E2E_PreparedEngine_DisposeAsync_"></a>
<a id="E2E_PreparedEngine_DisposeAsync"></a>

### DisposeAsync()


```csharp
public ValueTask DisposeAsync()
```


Closes the contexts still open, then the runtime. A second call returns the first one's outcome.

**Returns:** [ValueTask](https://learn.microsoft.com/dotnet/api/system.threading.tasks.valuetask)
