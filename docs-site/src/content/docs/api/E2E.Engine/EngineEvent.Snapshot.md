---
title: "EngineEvent.Snapshot"
description: "A screen for the trace: what a locate matched against, or one read right after an action. Never an observation: its refs are not valid for Perform. Only emit..."
editUrl: false
prev: false
next: false
sidebar:
  label: "EngineEvent.Snapshot"
  hidden: true
---

<a id="E2E_Engine_EngineEvent_Snapshot"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record EngineEvent.Snapshot : EngineEvent, IEquatable<EngineEvent>, IEquatable<EngineEvent.Snapshot>
```


A screen for the trace: what a locate matched against, or one read right after an action. Never an observation: its refs are not valid
for `Perform`. Only emitted when [Traced](/api/E2E.Engine/EngineOpenOptions/#E2E_Engine_EngineOpenOptions_Traced) was set. Upstream's `{ type: 'snapshot' }`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [EngineEvent](/api/E2E.Engine/EngineEvent/)

**Implements:** [IEquatable&lt;EngineEvent&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [IEquatable&lt;EngineEvent.Snapshot&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/EngineEvent.cs)

## Constructors

<a id="E2E_Engine_EngineEvent_Snapshot__ctor_"></a>
<a id="E2E_Engine_EngineEvent_Snapshot__ctor_E2E_Engine_EngineSnapshot_"></a>

### Snapshot(EngineSnapshot)


```csharp
public Snapshot(EngineSnapshot Screen)
```


A screen for the trace: what a locate matched against, or one read right after an action. Never an observation: its refs are not valid
for `Perform`. Only emitted when [Traced](/api/E2E.Engine/EngineOpenOptions/#E2E_Engine_EngineOpenOptions_Traced) was set. Upstream's `{ type: 'snapshot' }`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Screen` | [EngineSnapshot](/api/E2E.Engine/EngineSnapshot/) | The screen. Upstream's `snapshot`. |

## Properties

<a id="E2E_Engine_EngineEvent_Snapshot_Screen_"></a>
<a id="E2E_Engine_EngineEvent_Snapshot_Screen"></a>

### Screen


```csharp
public EngineSnapshot Screen { get; init; }
```


The screen. Upstream's `snapshot`.

**Value:** [EngineSnapshot](/api/E2E.Engine/EngineSnapshot/)
