---
title: "CacheEntry"
description: "A recording of one verified act. Its file name is the hash of a trace cache key (TraceCacheKeyHash): the cache schema, the replay policy version, the project..."
editUrl: false
prev: false
next: false
sidebar:
  label: "CacheEntry"
  hidden: true
---

<a id="E2E_CacheEntry"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed class CacheEntry
```


A recording of one verified `act`. Its file name is the hash of a trace cache key (`TraceCacheKeyHash`):
the cache schema, the replay policy version, the project, the test, the target, the engine's name and contract version, the app's
identity, the instruction's and params' digests, the agent's name, a digest of the agent's redacted context, and which repeat of
that same call in the attempt it is. The model id and the engine's package version are not part of the key.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Cache/StepCache.cs)

## Properties

<a id="E2E_CacheEntry_Actions_"></a>
<a id="E2E_CacheEntry_Actions"></a>

### Actions


```csharp
public List<RecordedAction> Actions { get; set; }
```


**Value:** [List&lt;RecordedAction&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.list-1)

<a id="E2E_CacheEntry_Actor_"></a>
<a id="E2E_CacheEntry_Actor"></a>

### Actor


```csharp
public string? Actor { get; set; }
```


Upstream's `recordedFor.actor`: the name of the context the step ran on, when it is one `context.create()` made. Part of the key,
so two contexts given the same instruction record apart. Null for the test's own.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_CacheEntry_Agent_"></a>
<a id="E2E_CacheEntry_Agent"></a>

### Agent


```csharp
public string? Agent { get; set; }
```


Name of the configured agent the step ran with. A secret value in it is masked.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_CacheEntry_AssertionDigest_"></a>
<a id="E2E_CacheEntry_AssertionDigest"></a>

### AssertionDigest


```csharp
public string? AssertionDigest { get; set; }
```


Upstream's `assertionDigest` of an assertion recording: a check-only assertion must see the same evidence the judge evaluated.
Null on an action recording.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_CacheEntry_CallDigest_"></a>
<a id="E2E_CacheEntry_CallDigest"></a>

### CallDigest


```csharp
public string? CallDigest { get; set; }
```


Upstream's `recordedFor.callDigest` of a `RecordingSource`: one lookup digest naming the call, for a store that keeps only
the human labels. Null on an entry recorded with the full provenance.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_CacheEntry_CallIndex_"></a>
<a id="E2E_CacheEntry_CallIndex"></a>

### CallIndex


```csharp
public int? CallIndex { get; set; }
```


Zero-based repeat of the step among identical acts in the attempt.

**Value:** [int?](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_CacheEntry_CreatedAt_"></a>
<a id="E2E_CacheEntry_CreatedAt"></a>

### CreatedAt


```csharp
public string? CreatedAt { get; set; }
```


Upstream's `createdAt` of a trace entry: when it was recorded, as an RFC 3339 UTC timestamp. The file store sets it on an entry
that has none.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_CacheEntry_EndRoute_"></a>
<a id="E2E_CacheEntry_EndRoute"></a>

### EndRoute


```csharp
public string? EndRoute { get; set; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_CacheEntry_Engine_"></a>
<a id="E2E_CacheEntry_Engine"></a>

### Engine


```csharp
public string? Engine { get; set; }
```


The engine platform the step ran on. Null on an entry recorded before it was stored.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_CacheEntry_IdentityDigest_"></a>
<a id="E2E_CacheEntry_IdentityDigest"></a>

### IdentityDigest


```csharp
public string? IdentityDigest { get; set; }
```


Upstream's `recordedFor.identityDigest`: SHA-256 of the whole redacted test id, target id, and agent name, only when one of them
is longer than an entry keeps or ends like a cut (`TextRules.BoundIsAmbiguous`): two steps whose stored text is the same
share the digest only when their names differ in a secret value alone. Null on an entry recorded before it was stored, or whose names are kept whole.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_CacheEntry_Instruction_"></a>
<a id="E2E_CacheEntry_Instruction"></a>

### Instruction


```csharp
public string? Instruction { get; set; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_CacheEntry_KeyedBy_"></a>
<a id="E2E_CacheEntry_KeyedBy"></a>

### KeyedBy


```csharp
[JsonConverter(typeof(KeyContextConverter))]
public TraceKeyContext? KeyedBy { get; set; }
```


Upstream's `keyedBy`: the parts of the key outside the step itself, as they were when it was recorded. Provenance, never read
by a replay: when a step's key no longer finds this entry, comparing it with the run's says what changed. Null on an older entry.

**Value:** [TraceKeyContext](/api/E2E/TraceKeyContext/)

<a id="E2E_CacheEntry_KeyedByFingerprint_"></a>
<a id="E2E_CacheEntry_KeyedByFingerprint"></a>

### KeyedByFingerprint


```csharp
public string? KeyedByFingerprint { get; set; }
```


The fingerprint form of upstream's `keyedBy`, one 8-character hash per key context field, which is all a recording file keeps.
Set on an entry read from a file in place of [KeyedBy](#E2E_CacheEntry_KeyedBy).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_CacheEntry_ParamsDigest_"></a>
<a id="E2E_CacheEntry_ParamsDigest"></a>

### ParamsDigest


```csharp
public string? ParamsDigest { get; set; }
```


SHA-256 of the params as the key holds them, a placeholder for each unique value.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_CacheEntry_RecordedBy_"></a>
<a id="E2E_CacheEntry_RecordedBy"></a>

### RecordedBy


```csharp
[JsonConverter(typeof(OptionalTextConverter))]
public string? RecordedBy { get; set; }
```


The configured model that recorded the step, as [Name](/api/E2E/IAgentModel/#E2E_IAgentModel_Name) spells it (provider and model id together).
Null on an entry recorded before it was stored, or by an agent with no configured model. It never keys the entry.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_CacheEntry_Route_"></a>
<a id="E2E_CacheEntry_Route"></a>

### Route


```csharp
public string? Route { get; set; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_CacheEntry_Schema_"></a>
<a id="E2E_CacheEntry_Schema"></a>

### Schema


```csharp
public int Schema { get; set; }
```


**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32)

<a id="E2E_CacheEntry_Summary_"></a>
<a id="E2E_CacheEntry_Summary"></a>

### Summary


```csharp
public string? Summary { get; set; }
```


Upstream's `summary` of a trace: the recorded run's verdict, which a whole replay answers with. Null on an entry recorded before
it was stored: upstream refuses such an entry, the port keeps reading it and answers "step passed" (.NET-only leniency, so recorded
caches stay readable).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_CacheEntry_TargetId_"></a>
<a id="E2E_CacheEntry_TargetId"></a>

### TargetId


```csharp
public string? TargetId { get; set; }
```


Upstream's `recordedFor.targetId`: the name of the target the step ran on. Provenance, never read by a replay: the target is already in
the key. A secret value in it is masked. Null on an entry recorded before it was stored.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_CacheEntry_Test_"></a>
<a id="E2E_CacheEntry_Test"></a>

### Test


```csharp
public string? Test { get; set; }
```


The test title. A secret value in it is masked.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_CacheEntry_Truncated_"></a>
<a id="E2E_CacheEntry_Truncated"></a>

### Truncated


```csharp
public bool? Truncated { get; set; }
```


Upstream's `truncated`: the recording is withheld from replay because it cannot be stored faithfully: it passed the action cap
(`MaxTraceActions`), a replay input held a secret or passed `MaxTraceInputChars`, or a target had no
descriptor a replay could re-find it by. It still documents what happened; a replay never takes it (`decideTraceReplay`). Null when whole.

**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_CacheEntry_Verify_"></a>
<a id="E2E_CacheEntry_Verify"></a>

### Verify


```csharp
public List<ReplayCheck>? Verify { get; set; }
```


Upstream's `verify`: the checks that must all pass before a complete replay can finish. Null on an entry recorded before checks.

**Value:** [List&lt;ReplayCheck&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.list-1)
