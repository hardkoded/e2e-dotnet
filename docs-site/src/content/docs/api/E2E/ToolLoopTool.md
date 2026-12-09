---
title: "ToolLoopTool"
description: "One tool of a loop's vocabulary: what the model is told, and what runs when it calls it. Upstream's tools are AI SDK tools, which the port has no counterpart..."
editUrl: false
prev: false
next: false
sidebar:
  label: "ToolLoopTool"
  hidden: true
---

<a id="E2E_ToolLoopTool"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed record ToolLoopTool : IEquatable<ToolLoopTool>
```


One tool of a loop's vocabulary: what the model is told, and what runs when it calls it. Upstream's tools are AI SDK tools,
which the port has no counterpart of, so this is the .NET shape of one entry of its `ToolSet`. A tool that throws
is read by the model as a failed call, except a hard stop of the step, which ends the loop.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;ToolLoopTool&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Agent/ToolLoop.cs)

## Constructors

<a id="E2E_ToolLoopTool__ctor_"></a>
<a id="E2E_ToolLoopTool__ctor_E2E_ModelTool_System_Func_E2E_ModelToolCall_System_Threading_CancellationToken_System_Threading_Tasks_Task_E2E_ToolLoopResult___"></a>

### `ToolLoopTool(ModelTool, Func<ModelToolCall, CancellationToken, Task<ToolLoopResult>>)`


```csharp
public ToolLoopTool(ModelTool Definition, Func<ModelToolCall, CancellationToken, Task<ToolLoopResult>> ExecuteAsync)
```


One tool of a loop's vocabulary: what the model is told, and what runs when it calls it. Upstream's tools are AI SDK tools,
which the port has no counterpart of, so this is the .NET shape of one entry of its `ToolSet`. A tool that throws
is read by the model as a failed call, except a hard stop of the step, which ends the loop.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Definition` | [ModelTool](/api/E2E/ModelTool/) | The name, the description, and the input schema the model sees. |
| `ExecuteAsync` | [Func&lt;ModelToolCall, CancellationToken, Task&lt;ToolLoopResult&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-3) | Runs the call and answers what the model reads. |

## Properties

<a id="E2E_ToolLoopTool_Definition_"></a>
<a id="E2E_ToolLoopTool_Definition"></a>

### Definition


```csharp
public ModelTool Definition { get; init; }
```


The name, the description, and the input schema the model sees.

**Value:** [ModelTool](/api/E2E/ModelTool/)

<a id="E2E_ToolLoopTool_ExecuteAsync_"></a>
<a id="E2E_ToolLoopTool_ExecuteAsync"></a>

### ExecuteAsync


```csharp
public Func<ModelToolCall, CancellationToken, Task<ToolLoopResult>> ExecuteAsync { get; init; }
```


Runs the call and answers what the model reads.

**Value:** [Func&lt;ModelToolCall, CancellationToken, Task&lt;ToolLoopResult&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-3)

## Methods

<a id="E2E_ToolLoopTool_FromOutputs_"></a>
<a id="E2E_ToolLoopTool_FromOutputs_E2E_ModelTool_System_Func_E2E_ModelToolCall_System_Threading_CancellationToken_System_Collections_Generic_IAsyncEnumerable_E2E_ToolLoopResult___"></a>

### `FromOutputs(ModelTool, Func<ModelToolCall, CancellationToken, IAsyncEnumerable<ToolLoopResult>>)`


```csharp
public static ToolLoopTool FromOutputs(ModelTool definition, Func<ModelToolCall, CancellationToken, IAsyncEnumerable<ToolLoopResult>> executeOutputs)
```


A tool whose call answers an async sequence, as upstream's tool may return an async iterable: the earlier outputs are preliminary
and the last one is the output the model reads. Upstream's `relayOutputs` reads the iterable to its end before the call
settles, so a verdict sent in the same turn waits for it; a sequence that throws is a failed call, and one whose last output is
a failure refuses that verdict the way a failed result does.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `definition` | [ModelTool](/api/E2E/ModelTool/) | The name, the description, and the input schema the model sees. |
| `executeOutputs` | [Func&lt;ModelToolCall, CancellationToken, IAsyncEnumerable&lt;ToolLoopResult&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-3) | Runs the call and yields its outputs. |

**Returns:** [ToolLoopTool](./)

<a id="E2E_ToolLoopTool_FromResult_"></a>
<a id="E2E_ToolLoopTool_FromResult_E2E_ModelTool_System_Func_E2E_ModelToolCall_System_Threading_CancellationToken_System_Threading_Tasks_Task_System_Text_Json_Nodes_JsonNode___System_Func_System_Text_Json_Nodes_JsonObject_System_Text_Json_Nodes_JsonNode_E2E_AgentToolModelOutput__"></a>

### `FromResult(ModelTool, Func<ModelToolCall, CancellationToken, Task<JsonNode?>>, Func<JsonObject, JsonNode?, AgentToolModelOutput>?)`


```csharp
public static ToolLoopTool FromResult(ModelTool definition, Func<ModelToolCall, CancellationToken, Task<JsonNode?>> executeAsync, Func<JsonObject, JsonNode?, AgentToolModelOutput>? toModelOutput = null)
```


A tool whose call answers a structured value, as upstream's tool returns an object with an optional `toModelOutput`. The model reads
what `toModelOutput` renders, else the result's JSON. The harness does not record the call: the loop records a call to a
tool it was handed as a replay-ending gap.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `definition` | [ModelTool](/api/E2E/ModelTool/) | The name, the description, and the input schema the model sees. |
| `executeAsync` | [Func&lt;ModelToolCall, CancellationToken, Task&lt;JsonNode&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-3) | Runs the call and answers its result. |
| `toModelOutput` | [Func&lt;JsonObject, JsonNode, AgentToolModelOutput&gt;](https://learn.microsoft.com/dotnet/api/system.func-3) | Renders the result for the model. Null sends its JSON. |

**Returns:** [ToolLoopTool](./)
