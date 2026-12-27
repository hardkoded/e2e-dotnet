---
title: "VerdictToolOptions"
description: "Upstream's VerdictToolOptions: whether the conclusion tool offers verify beside the verdict."
editUrl: false
prev: false
next: false
sidebar:
  label: "VerdictToolOptions"
  hidden: true
---

<a id="E2E_VerdictToolOptions"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed class VerdictToolOptions
```


Upstream's `VerdictToolOptions`: whether the conclusion tool offers `verify` beside the verdict.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Agent/AgentTools.cs)

## Properties

<a id="E2E_VerdictToolOptions_Checks_"></a>
<a id="E2E_VerdictToolOptions_Checks"></a>

### Checks


```csharp
public bool Checks { get; init; }
```


Offers `verify`, validating each proposal with `readChecks` (upstream's `checks: true`).

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_VerdictToolOptions_RecordChecks_"></a>
<a id="E2E_VerdictToolOptions_RecordChecks"></a>

### RecordChecks


```csharp
public RecordChecksDelegate? RecordChecks { get; init; }
```


Offers `verify`, turning each proposal into durable checks with this callback (upstream's function form of
`checks`). The session supplies it when recording.

**Value:** [RecordChecksDelegate](/api/E2E/RecordChecksDelegate/)
