---
title: "RecordChecksDelegate"
description: "Upstream's StepExecutorContext['recordChecks']: turns a proposed verify list into durable checks, or a rejection."
editUrl: false
prev: false
next: false
sidebar:
  label: "RecordChecksDelegate"
  hidden: true
---

<a id="E2E_RecordChecksDelegate"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public delegate ReplayCheckDecision RecordChecksDelegate(JsonNode? proposal)
```


Upstream's `StepExecutorContext['recordChecks']`: turns a proposed verify list into durable checks, or a rejection.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `proposal` | [JsonNode](https://learn.microsoft.com/dotnet/api/system.text.json.nodes.jsonnode) |  |

**Returns:** [ReplayCheckDecision](/api/E2E/ReplayCheckDecision/)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Agent/Executor.cs)
