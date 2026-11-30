---
title: "StepProgressCache"
description: "Upstream's Pick<StepCacheInfo, 'mode' | 'reason'>: how the replay cache took part in a step."
editUrl: false
prev: false
next: false
sidebar:
  label: "StepProgressCache"
  hidden: true
---

<a id="E2E_Reports_StepProgressCache"></a>

Namespace: [E2E.Reports](/api/E2E.Reports/)


```csharp
public sealed record StepProgressCache : IEquatable<StepProgressCache>
```


Upstream's `Pick<StepCacheInfo, 'mode' | 'reason'>`: how the replay cache took part in a step.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;StepProgressCache&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Report/StepProgress.cs)

## Constructors

<a id="E2E_Reports_StepProgressCache__ctor_"></a>
<a id="E2E_Reports_StepProgressCache__ctor_E2E_Reports_CacheMode_System_Nullable_E2E_Reports_CacheMissReason__"></a>

### StepProgressCache(CacheMode, CacheMissReason?)


```csharp
public StepProgressCache(CacheMode Mode, CacheMissReason? Reason = null)
```


Upstream's `Pick<StepCacheInfo, 'mode' | 'reason'>`: how the replay cache took part in a step.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Mode` | [CacheMode](/api/E2E.Reports/CacheMode/) |  |
| `Reason` | `CacheMissReason?` |  |

## Properties

<a id="E2E_Reports_StepProgressCache_Mode_"></a>
<a id="E2E_Reports_StepProgressCache_Mode"></a>

### Mode


```csharp
public CacheMode Mode { get; init; }
```


**Value:** [CacheMode](/api/E2E.Reports/CacheMode/)

<a id="E2E_Reports_StepProgressCache_Reason_"></a>
<a id="E2E_Reports_StepProgressCache_Reason"></a>

### Reason


```csharp
public CacheMissReason? Reason { get; init; }
```


**Value:** `CacheMissReason?`
