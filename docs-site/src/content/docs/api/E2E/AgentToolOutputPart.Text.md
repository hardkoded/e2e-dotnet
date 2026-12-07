---
title: "AgentToolOutputPart.Text"
description: "Text."
editUrl: false
prev: false
next: false
sidebar:
  label: "AgentToolOutputPart.Text"
  hidden: true
---

<a id="E2E_AgentToolOutputPart_Text"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed record AgentToolOutputPart.Text : AgentToolOutputPart, IEquatable<AgentToolOutputPart>, IEquatable<AgentToolOutputPart.Text>
```


Text.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [AgentToolOutputPart](/api/E2E/AgentToolOutputPart/)

**Implements:** [IEquatable&lt;AgentToolOutputPart&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [IEquatable&lt;AgentToolOutputPart.Text&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Agent/AgentTool.cs)

## Constructors

<a id="E2E_AgentToolOutputPart_Text__ctor_"></a>
<a id="E2E_AgentToolOutputPart_Text__ctor_System_String_"></a>

### Text(string)


```csharp
public Text(string Value)
```


Text.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Value` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

## Properties

<a id="E2E_AgentToolOutputPart_Text_Value_"></a>
<a id="E2E_AgentToolOutputPart_Text_Value"></a>

### Value


```csharp
public string Value { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
