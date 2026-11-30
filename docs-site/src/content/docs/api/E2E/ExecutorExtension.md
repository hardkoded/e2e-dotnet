---
title: "ExecutorExtension"
description: "What Extend(ExecutorExtension) adds to an executor for a run that needs more than the project configured. Upstream's ExecutorExtension."
editUrl: false
prev: false
next: false
sidebar:
  label: "ExecutorExtension"
  hidden: true
---

<a id="E2E_ExecutorExtension"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed class ExecutorExtension
```


What [Extend(ExecutorExtension)](/api/E2E/IStepExecutor/#E2E_IStepExecutor_Extend_E2E_ExecutorExtension_) adds to an executor for a run that needs more than the project configured. Upstream's `ExecutorExtension`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Agent/Executor.cs)

## Properties

<a id="E2E_ExecutorExtension_System_"></a>
<a id="E2E_ExecutorExtension_System"></a>

### System


```csharp
public string? System { get; init; }
```


Guidance appended to the executor's own rules.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_ExecutorExtension_Tools_"></a>
<a id="E2E_ExecutorExtension_Tools"></a>

### Tools


```csharp
public IReadOnlyDictionary<string, AgentTool>? Tools { get; init; }
```


Tools from [AgentTool](/api/E2E/AgentTool/) offered beside the executor's own, by name.

**Value:** [IReadOnlyDictionary&lt;string, AgentTool&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)
