---
title: "AgentTool"
description: "A project tool the agent offers to the model beside its own: upstream's defineTool. It declares whether it changes the application and which platforms it is..."
editUrl: false
prev: false
next: false
sidebar:
  label: "AgentTool"
  hidden: true
---

<a id="E2E_AgentTool"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed class AgentTool
```


A project tool the agent offers to the model beside its own: upstream's `defineTool`. It declares whether it
changes the application and which platforms it is offered on; the agent owns dispatch and accounting. The tool's
name is its key in [Tools](/api/E2E/AgentOptions/#E2E_AgentOptions_Tools).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Agent/AgentTool.cs)

## Constructors

<a id="E2E_AgentTool__ctor_"></a>
<a id="E2E_AgentTool__ctor_System_String_System_Text_Json_Nodes_JsonObject_System_Boolean_System_Func_System_Text_Json_Nodes_JsonObject_E2E_AgentToolContext_System_Threading_CancellationToken_System_Threading_Tasks_Task_System_String___System_Collections_Generic_IReadOnlyList_System_String__"></a>

### `AgentTool(string, JsonObject, bool, Func<JsonObject, AgentToolContext, CancellationToken, Task<string>>, IReadOnlyList<string>?)`


```csharp
public AgentTool(string description, JsonObject inputSchema, bool mutates, Func<JsonObject, AgentToolContext, CancellationToken, Task<string>> executeAsync, IReadOnlyList<string>? platforms = null)
```


A tool that reaches the harness through [AgentToolContext](/api/E2E/AgentToolContext/): upstream's `getToolContext`. It can look at
the screen (a read-only tool only) and keep what it saw as a screenshot of the step.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `description` | [string](https://learn.microsoft.com/dotnet/api/system.string) | What the model is told the tool does. |
| `inputSchema` | [JsonObject](https://learn.microsoft.com/dotnet/api/system.text.json.nodes.jsonobject) | The JSON schema of the tool's input. |
| `mutates` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) | Whether running the tool can change the application. A mutating tool takes an action slot and ends replay of the step. |
| `executeAsync` | [Func&lt;JsonObject, AgentToolContext, CancellationToken, Task&lt;string&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-4) | Runs the tool with its input as the model wrote it and the context of the step, and answers what the model reads. |
| `platforms` | [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1) | The engine platforms the tool is offered on. Null means every platform. |

<a id="E2E_AgentTool__ctor_System_String_System_Text_Json_Nodes_JsonObject_System_Boolean_System_Func_System_Text_Json_Nodes_JsonObject_E2E_AgentToolContext_System_Threading_CancellationToken_System_Threading_Tasks_Task_System_Text_Json_Nodes_JsonNode___System_Collections_Generic_IReadOnlyList_System_String__System_Func_System_Text_Json_Nodes_JsonObject_System_Text_Json_Nodes_JsonNode_E2E_AgentToolModelOutput__System_Func_System_Text_Json_Nodes_JsonObject_System_Threading_CancellationToken_System_Threading_Tasks_Task_System_Boolean___"></a>

### `AgentTool(string, JsonObject, bool, Func<JsonObject, AgentToolContext, CancellationToken, Task<JsonNode?>>, IReadOnlyList<string>?, Func<JsonObject, JsonNode?, AgentToolModelOutput>?, Func<JsonObject, CancellationToken, Task<bool>>?)`


```csharp
public AgentTool(string description, JsonObject inputSchema, bool mutates, Func<JsonObject, AgentToolContext, CancellationToken, Task<JsonNode?>> executeAsync, IReadOnlyList<string>? platforms = null, Func<JsonObject, JsonNode?, AgentToolModelOutput>? toModelOutput = null, Func<JsonObject, CancellationToken, Task<bool>>? needsApproval = null)
```


A tool that answers a structured value: upstream's `execute` returning an object, with an optional `toModelOutput`. A result
is read by the model as its JSON, cut at 16 KiB, unless `toModelOutput` renders it; it is redacted first, a number
that spells a configured secret included. A read-only tool without a `toModelOutput` replays in a cached run: its result is
compared with the recorded one, and the step hands over to the agent when it differs (under `cache.strict` it fails with
`REPLAY_MISSING` instead). With a `toModelOutput`, the converter gets numbers unredacted and its rendered text is redacted before the model reads it.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `description` | [string](https://learn.microsoft.com/dotnet/api/system.string) | What the model is told the tool does. |
| `inputSchema` | [JsonObject](https://learn.microsoft.com/dotnet/api/system.text.json.nodes.jsonobject) | The JSON schema of the tool's input. |
| `mutates` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) | Whether running the tool can change the application. A mutating tool takes an action slot and ends replay of the step. |
| `executeAsync` | [Func&lt;JsonObject, AgentToolContext, CancellationToken, Task&lt;JsonNode&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-4) | Runs the tool with its input as the model wrote it and the context of the step, and answers its result. |
| `platforms` | [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1) | The engine platforms the tool is offered on. Null means every platform. |
| `toModelOutput` | [Func&lt;JsonObject, JsonNode, AgentToolModelOutput&gt;](https://learn.microsoft.com/dotnet/api/system.func-3) | Renders the result for the model (text is redacted, numbers are not until the rendered text is) from the call's input and the result, upstream's `toModelOutput({ input, output })`. Null sends the result's JSON. |
| `needsApproval` | [Func&lt;JsonObject, CancellationToken, Task&lt;bool&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-3) | Decides per call whether the tool asks for approval, upstream's `needsApproval`. A tool that sets it is never replayed from a cache: the recording ends there as a gap. |

<a id="E2E_AgentTool__ctor_System_String_System_Text_Json_Nodes_JsonObject_System_Boolean_System_Func_System_Text_Json_Nodes_JsonObject_System_Threading_CancellationToken_System_Threading_Tasks_Task_System_String___System_Collections_Generic_IReadOnlyList_System_String__"></a>

### `AgentTool(string, JsonObject, bool, Func<JsonObject, CancellationToken, Task<string>>, IReadOnlyList<string>?)`


```csharp
public AgentTool(string description, JsonObject inputSchema, bool mutates, Func<JsonObject, CancellationToken, Task<string>> executeAsync, IReadOnlyList<string>? platforms = null)
```


**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `description` | [string](https://learn.microsoft.com/dotnet/api/system.string) | What the model is told the tool does. |
| `inputSchema` | [JsonObject](https://learn.microsoft.com/dotnet/api/system.text.json.nodes.jsonobject) | The JSON schema of the tool's input. |
| `mutates` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) | Whether running the tool can change the application. A mutating tool takes an action slot and ends replay of the step. |
| `executeAsync` | [Func&lt;JsonObject, CancellationToken, Task&lt;string&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-3) | Runs the tool with its input as the model wrote it, and answers what the model reads. |
| `platforms` | [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1) | The engine platforms the tool is offered on. Null means every platform. |

## Properties

<a id="E2E_AgentTool_Description_"></a>
<a id="E2E_AgentTool_Description"></a>

### Description


```csharp
public string Description { get; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_AgentTool_ExecuteAsync_"></a>
<a id="E2E_AgentTool_ExecuteAsync"></a>

### ExecuteAsync


```csharp
public Func<JsonObject, CancellationToken, Task<string>> ExecuteAsync { get; }
```


Runs the tool with no step around it, and answers what the model would read: the text of a text result, the tool's own rendering, or
the JSON of a structured one. A tool that reads its [AgentToolContext](/api/E2E/AgentToolContext/) fails there.

**Value:** [Func&lt;JsonObject, CancellationToken, Task&lt;string&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-3)

<a id="E2E_AgentTool_InputSchema_"></a>
<a id="E2E_AgentTool_InputSchema"></a>

### InputSchema


```csharp
public JsonObject InputSchema { get; }
```


**Value:** [JsonObject](https://learn.microsoft.com/dotnet/api/system.text.json.nodes.jsonobject)

<a id="E2E_AgentTool_Mutates_"></a>
<a id="E2E_AgentTool_Mutates"></a>

### Mutates


```csharp
public bool Mutates { get; }
```


**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_AgentTool_NeedsApproval_"></a>
<a id="E2E_AgentTool_NeedsApproval"></a>

### NeedsApproval


```csharp
public Func<JsonObject, CancellationToken, Task<bool>>? NeedsApproval { get; }
```


Upstream's `needsApproval`: decides per call whether the tool asks for approval. Null means it never does.

**Value:** [Func&lt;JsonObject, CancellationToken, Task&lt;bool&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-3)

<a id="E2E_AgentTool_Platforms_"></a>
<a id="E2E_AgentTool_Platforms"></a>

### Platforms


```csharp
public IReadOnlyList<string>? Platforms { get; }
```


The platforms the tool is offered on. Null means every platform.

**Value:** [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

## Methods

<a id="E2E_AgentTool_AppliesTo_"></a>
<a id="E2E_AgentTool_AppliesTo_System_String_"></a>

### AppliesTo(string)


```csharp
public bool AppliesTo(string platform)
```


True when the tool is offered on `platform`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `platform` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)
