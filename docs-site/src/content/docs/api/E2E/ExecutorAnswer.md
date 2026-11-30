---
title: "ExecutorAnswer"
description: "An executor's reply to one ExecutorQuestion, with what its model reported of the call. Upstream's ExecutorAnswer."
editUrl: false
prev: false
next: false
sidebar:
  label: "ExecutorAnswer"
  hidden: true
---

<a id="E2E_ExecutorAnswer"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed class ExecutorAnswer : ExecutorModelCall
```


An executor's reply to one [ExecutorQuestion](/api/E2E/ExecutorQuestion/), with what its model reported of the call. Upstream's `ExecutorAnswer`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [ExecutorModelCall](/api/E2E/ExecutorModelCall/)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Agent/Executor.cs)

## Properties

<a id="E2E_ExecutorAnswer_Text_"></a>
<a id="E2E_ExecutorAnswer_Text"></a>

### Text


```csharp
public required string Text { get; init; }
```


The model's reply: one JSON value, alone or in a code fence.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
