---
title: "AgentToolModelOutput.Text"
description: "Text, or an error's text when IsError is set (upstream's text and error-text)."
editUrl: false
prev: false
next: false
sidebar:
  label: "AgentToolModelOutput.Text"
  hidden: true
---

<a id="E2E_AgentToolModelOutput_Text"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed record AgentToolModelOutput.Text : AgentToolModelOutput, IEquatable<AgentToolModelOutput>, IEquatable<AgentToolModelOutput.Text>
```


Text, or an error's text when `IsError` is set (upstream's `text` and `error-text`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [AgentToolModelOutput](/api/E2E/AgentToolModelOutput/)

**Implements:** [IEquatable&lt;AgentToolModelOutput&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [IEquatable&lt;AgentToolModelOutput.Text&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Agent/AgentTool.cs)

## Constructors

<a id="E2E_AgentToolModelOutput_Text__ctor_"></a>
<a id="E2E_AgentToolModelOutput_Text__ctor_System_String_System_Boolean_"></a>

### Text(string, bool)


```csharp
public Text(string Value, bool IsError = false)
```


Text, or an error's text when `IsError` is set (upstream's `text` and `error-text`).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Value` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `IsError` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) |  |

## Properties

<a id="E2E_AgentToolModelOutput_Text_IsError_"></a>
<a id="E2E_AgentToolModelOutput_Text_IsError"></a>

### IsError


```csharp
public bool IsError { get; init; }
```


**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_AgentToolModelOutput_Text_Value_"></a>
<a id="E2E_AgentToolModelOutput_Text_Value"></a>

### Value


```csharp
public string Value { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
