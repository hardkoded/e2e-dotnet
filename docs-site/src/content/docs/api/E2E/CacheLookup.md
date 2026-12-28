---
title: "CacheLookup"
description: "What one Read(string) found (upstream's CacheReadResult)."
editUrl: false
prev: false
next: false
sidebar:
  label: "CacheLookup"
  hidden: true
---

<a id="E2E_CacheLookup"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed class CacheLookup
```


What one [Read(string)](/api/E2E/IStepCache/#E2E_IStepCache_Read_System_String_) found (upstream's `CacheReadResult`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Cache/Store.cs)

## Properties

<a id="E2E_CacheLookup_Bytes_"></a>
<a id="E2E_CacheLookup_Bytes"></a>

### Bytes


```csharp
public long? Bytes { get; init; }
```


The size of the stored entry, when it was read.

**Value:** [long?](https://learn.microsoft.com/dotnet/api/system.int64)

<a id="E2E_CacheLookup_Detail_"></a>
<a id="E2E_CacheLookup_Detail"></a>

### Detail


```csharp
public string? Detail { get; init; }
```


Upstream's `reason` of an invalid entry: what is wrong with it, naming the file and field. Null otherwise.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_CacheLookup_Edited_"></a>
<a id="E2E_CacheLookup_Edited"></a>

### Edited


```csharp
public bool Edited { get; init; }
```


Set when a person changed the recording after it was written; a file store never overwrites or evicts it.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_CacheLookup_Entry_"></a>
<a id="E2E_CacheLookup_Entry"></a>

### Entry


```csharp
public CacheEntry? Entry { get; init; }
```


**Value:** [CacheEntry](/api/E2E/CacheEntry/)

<a id="E2E_CacheLookup_Locked_"></a>
<a id="E2E_CacheLookup_Locked"></a>

### Locked


```csharp
public bool Locked { get; init; }
```


Set when a writer lock is left on the entry's key, which blocks writes until it is removed.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_CacheLookup_Reason_"></a>
<a id="E2E_CacheLookup_Reason"></a>

### Reason


```csharp
public string? Reason { get; init; }
```


`no-entry` or `invalid-entry` (an unreadable or oversized entry, or a key that is not a SHA-256 digest) when [Entry](#E2E_CacheLookup_Entry) is null.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
