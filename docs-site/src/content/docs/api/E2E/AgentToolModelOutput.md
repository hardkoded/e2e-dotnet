---
title: "AgentToolModelOutput"
description: "What a project tool's toModelOutput hands the model (upstream's ModelOutput): text, JSON, or a list of text and media parts. Each of text and JSON can be mar..."
editUrl: false
prev: false
next: false
sidebar:
  label: "AgentToolModelOutput"
  hidden: true
---

<a id="E2E_AgentToolModelOutput"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public abstract record AgentToolModelOutput : IEquatable<AgentToolModelOutput>
```


What a project tool's `toModelOutput` hands the model (upstream's `ModelOutput`): text, JSON, or a list of text and media parts.
Each of text and JSON can be marked an error. The first inline image of a content output goes to the model beside the text; any other media is shown as a placeholder.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;AgentToolModelOutput&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

**Derived:** [AgentToolModelOutput.Content](/api/E2E/AgentToolModelOutput.Content/), [AgentToolModelOutput.Json](/api/E2E/AgentToolModelOutput.Json/), [AgentToolModelOutput.Text](/api/E2E/AgentToolModelOutput.Text/)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Agent/AgentTool.cs)

## Properties

<a id="E2E_AgentToolModelOutput_Failed_"></a>
<a id="E2E_AgentToolModelOutput_Failed"></a>

### Failed


```csharp
public bool Failed { get; }
```


Whether the output is an error's: the step's failure streak counts it whatever its text says.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)
