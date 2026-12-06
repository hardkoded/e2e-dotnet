---
title: "AgentToolModelOutput.Content"
description: "Text and media parts (upstream's content)."
editUrl: false
prev: false
next: false
sidebar:
  label: "AgentToolModelOutput.Content"
  hidden: true
---

<a id="E2E_AgentToolModelOutput_Content"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed record AgentToolModelOutput.Content : AgentToolModelOutput, IEquatable<AgentToolModelOutput>, IEquatable<AgentToolModelOutput.Content>
```


Text and media parts (upstream's `content`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [AgentToolModelOutput](/api/E2E/AgentToolModelOutput/)

**Implements:** [IEquatable&lt;AgentToolModelOutput&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [IEquatable&lt;AgentToolModelOutput.Content&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Agent/AgentTool.cs)

## Constructors

<a id="E2E_AgentToolModelOutput_Content__ctor_"></a>
<a id="E2E_AgentToolModelOutput_Content__ctor_System_Collections_Generic_IReadOnlyList_E2E_AgentToolOutputPart__"></a>

### `Content(IReadOnlyList<AgentToolOutputPart>)`


```csharp
public Content(IReadOnlyList<AgentToolOutputPart> Parts)
```


Text and media parts (upstream's `content`).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Parts` | [IReadOnlyList&lt;AgentToolOutputPart&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1) |  |

## Properties

<a id="E2E_AgentToolModelOutput_Content_Parts_"></a>
<a id="E2E_AgentToolModelOutput_Content_Parts"></a>

### Parts


```csharp
public IReadOnlyList<AgentToolOutputPart> Parts { get; init; }
```


**Value:** [IReadOnlyList&lt;AgentToolOutputPart&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)
