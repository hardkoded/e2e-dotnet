---
title: "AgentToolOutputPart.Media"
description: "Media as base64 data, such as a PNG."
editUrl: false
prev: false
next: false
sidebar:
  label: "AgentToolOutputPart.Media"
  hidden: true
---

<a id="E2E_AgentToolOutputPart_Media"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed record AgentToolOutputPart.Media : AgentToolOutputPart, IEquatable<AgentToolOutputPart>, IEquatable<AgentToolOutputPart.Media>
```


Media as base64 data, such as a PNG.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [AgentToolOutputPart](/api/E2E/AgentToolOutputPart/)

**Implements:** [IEquatable&lt;AgentToolOutputPart&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [IEquatable&lt;AgentToolOutputPart.Media&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Agent/AgentTool.cs)

## Constructors

<a id="E2E_AgentToolOutputPart_Media__ctor_"></a>
<a id="E2E_AgentToolOutputPart_Media__ctor_System_String_System_String_"></a>

### Media(string, string)


```csharp
public Media(string Data, string MediaType)
```


Media as base64 data, such as a PNG.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Data` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `MediaType` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

## Properties

<a id="E2E_AgentToolOutputPart_Media_Data_"></a>
<a id="E2E_AgentToolOutputPart_Media_Data"></a>

### Data


```csharp
public string Data { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_AgentToolOutputPart_Media_MediaType_"></a>
<a id="E2E_AgentToolOutputPart_Media_MediaType"></a>

### MediaType


```csharp
public string MediaType { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
