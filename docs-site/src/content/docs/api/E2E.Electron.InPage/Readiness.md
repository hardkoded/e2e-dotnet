---
title: "Readiness"
description: "A page-side check's answer: ok, or why the node cannot take the action yet. Upstream's Readiness in in-page/node-ops.ts."
editUrl: false
prev: false
next: false
sidebar:
  label: "Readiness"
  hidden: true
---

<a id="E2E_Electron_InPage_Readiness"></a>

Namespace: [E2E.Electron.InPage](/api/E2E.Electron.InPage/)


```csharp
public sealed record Readiness : IEquatable<Readiness>
```


A page-side check's answer: ok, or why the node cannot take the action yet. Upstream's `Readiness` in `in-page/node-ops.ts`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;Readiness&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/InPage/NodeOps.cs)

## Properties

<a id="E2E_Electron_InPage_Readiness_Ok_"></a>
<a id="E2E_Electron_InPage_Readiness_Ok"></a>

### Ok


```csharp
[JsonPropertyName("ok")]
public bool Ok { get; init; }
```


Whether the node can take the action.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Electron_InPage_Readiness_Reason_"></a>
<a id="E2E_Electron_InPage_Readiness_Reason"></a>

### Reason


```csharp
[JsonPropertyName("reason")]
public string? Reason { get; init; }
```


Why it cannot, when [Ok](#E2E_Electron_InPage_Readiness_Ok) is false.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
