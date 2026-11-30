---
title: "ExecutorQuestion"
description: "One question of the judgment tier (WaitFor, Extract) put to an executor that answers them itself (AnswerAsync). Upstream's ExecutorQuestion. The runner has a..."
editUrl: false
prev: false
next: false
sidebar:
  label: "ExecutorQuestion"
  hidden: true
---

<a id="E2E_ExecutorQuestion"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed class ExecutorQuestion
```


One question of the judgment tier (`WaitFor`, `Extract`) put to an executor that answers them itself
(`AnswerAsync`). Upstream's `ExecutorQuestion`. The runner has already captured and redacted the
evidence, and it validates the answer and asks again when it is invalid.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Agent/Executor.cs)

## Properties

<a id="E2E_ExecutorQuestion_Attempt_"></a>
<a id="E2E_ExecutorQuestion_Attempt"></a>

### Attempt


```csharp
public required ExecutorAttempt Attempt { get; init; }
```


The attempt the question belongs to, so a session can live across its questions.

**Value:** [ExecutorAttempt](/api/E2E/ExecutorAttempt/)

<a id="E2E_ExecutorQuestion_Images_"></a>
<a id="E2E_ExecutorQuestion_Images"></a>

### Images


```csharp
public IReadOnlyList<ExecutorImage> Images { get; init; }
```


The masked screenshots that belong to the prompt, in order; empty unless the call asked for pixels.

**Value:** [IReadOnlyList&lt;ExecutorImage&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_ExecutorQuestion_Prompt_"></a>
<a id="E2E_ExecutorQuestion_Prompt"></a>

### Prompt


```csharp
public required string Prompt { get; init; }
```


Untrusted evidence and the instruction, which says what JSON the answer holds.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_ExecutorQuestion_System_"></a>
<a id="E2E_ExecutorQuestion_System"></a>

### System


```csharp
public required string System { get; init; }
```


Trusted runner policy, then trusted project context.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
