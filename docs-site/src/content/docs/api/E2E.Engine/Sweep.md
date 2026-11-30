---
title: "Sweep"
description: "The release step every provider's SweepAsync shares, whatever its service calls a lease (upstream sweep.ts)."
editUrl: false
prev: false
next: false
sidebar:
  label: "Sweep"
  hidden: true
---

<a id="E2E_Engine_Sweep"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public static class Sweep
```


The release step every provider's `SweepAsync` shares, whatever its service calls a lease (upstream `sweep.ts`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/Sweep.cs)

## Methods

<a id="E2E_Engine_Sweep_ReleaseEachAsync_"></a>
<a id="E2E_Engine_Sweep_ReleaseEachAsync_System_Collections_Generic_IReadOnlyList_System_String__System_Func_System_String_System_Threading_Tasks_Task_System_Boolean___System_Threading_CancellationToken_"></a>

### `ReleaseEachAsync(IReadOnlyList<string>, Func<string, Task<bool>>, CancellationToken)`


```csharp
public static Task<SweepOutcome> ReleaseEachAsync(IReadOnlyList<string> ids, Func<string, Task<bool>> release, CancellationToken cancellationToken = default)
```


Releases every lease a provider's sweep found at once, so a failed release never skips its siblings, and sorts them
by outcome. &lt;code class="paramref"&gt;release&lt;/code&gt; resolves to whether the service still had the lease open: one already gone
is neither released nor failed. The provider decides what a failure means, typically an error naming both lists and
the service timeout that ends what it could not release (upstream `releaseEach`). A call that times out is a failed
release; only a cancel of &lt;code class="paramref"&gt;cancellationToken&lt;/code&gt; is rethrown.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `ids` | [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1) |  |
| `release` | [Func&lt;string, Task&lt;bool&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-2) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;SweepOutcome&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)
