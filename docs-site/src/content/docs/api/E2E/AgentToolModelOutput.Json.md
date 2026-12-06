---
title: "AgentToolModelOutput.Json"
description: "A value the model reads as JSON, or an error's value when IsError is set (upstream's json and error-json)."
editUrl: false
prev: false
next: false
sidebar:
  label: "AgentToolModelOutput.Json"
  hidden: true
---

<a id="E2E_AgentToolModelOutput_Json"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed record AgentToolModelOutput.Json : AgentToolModelOutput, IEquatable<AgentToolModelOutput>, IEquatable<AgentToolModelOutput.Json>
```


A value the model reads as JSON, or an error's value when `IsError` is set (upstream's `json` and `error-json`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [AgentToolModelOutput](/api/E2E/AgentToolModelOutput/)

**Implements:** [IEquatable&lt;AgentToolModelOutput&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [IEquatable&lt;AgentToolModelOutput.Json&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Agent/AgentTool.cs)

## Constructors

<a id="E2E_AgentToolModelOutput_Json__ctor_"></a>
<a id="E2E_AgentToolModelOutput_Json__ctor_System_Text_Json_Nodes_JsonNode_System_Boolean_"></a>

### Json(JsonNode?, bool)


```csharp
public Json(JsonNode? Value, bool IsError = false)
```


A value the model reads as JSON, or an error's value when `IsError` is set (upstream's `json` and `error-json`).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Value` | [JsonNode](https://learn.microsoft.com/dotnet/api/system.text.json.nodes.jsonnode) |  |
| `IsError` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) |  |

## Properties

<a id="E2E_AgentToolModelOutput_Json_IsError_"></a>
<a id="E2E_AgentToolModelOutput_Json_IsError"></a>

### IsError


```csharp
public bool IsError { get; init; }
```


**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_AgentToolModelOutput_Json_Value_"></a>
<a id="E2E_AgentToolModelOutput_Json_Value"></a>

### Value


```csharp
public JsonNode? Value { get; init; }
```


**Value:** [JsonNode](https://learn.microsoft.com/dotnet/api/system.text.json.nodes.jsonnode)
