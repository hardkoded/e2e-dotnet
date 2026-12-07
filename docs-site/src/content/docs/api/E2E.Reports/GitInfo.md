---
title: "GitInfo"
description: "Where the code under test came from (upstream's GitInfo, internal/git-info.ts)."
editUrl: false
prev: false
next: false
sidebar:
  label: "GitInfo"
  hidden: true
---

<a id="E2E_Reports_GitInfo"></a>

Namespace: [E2E.Reports](/api/E2E.Reports/)


```csharp
public sealed record GitInfo : IEquatable<GitInfo>
```


Where the code under test came from (upstream's `GitInfo`, `internal/git-info.ts`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;GitInfo&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Report/Report.cs)

## Constructors

<a id="E2E_Reports_GitInfo__ctor_"></a>
<a id="E2E_Reports_GitInfo__ctor_System_String_System_String_System_Nullable_System_Boolean__"></a>

### GitInfo(string, string?, bool?)


```csharp
public GitInfo(string Commit, string? Branch = null, bool? Dirty = null)
```


Where the code under test came from (upstream's `GitInfo`, `internal/git-info.ts`).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `Commit` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The commit the working tree is checked out at. |
| `Branch` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The branch name; null on a detached HEAD or when only the commit is known. |
| `Dirty` | [bool?](https://learn.microsoft.com/dotnet/api/system.boolean) | True when tracked files differ from the commit; null when git could not say. |

## Properties

<a id="E2E_Reports_GitInfo_Branch_"></a>
<a id="E2E_Reports_GitInfo_Branch"></a>

### Branch


```csharp
public string? Branch { get; init; }
```


The branch name; null on a detached HEAD or when only the commit is known.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Reports_GitInfo_Commit_"></a>
<a id="E2E_Reports_GitInfo_Commit"></a>

### Commit


```csharp
public string Commit { get; init; }
```


The commit the working tree is checked out at.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Reports_GitInfo_Dirty_"></a>
<a id="E2E_Reports_GitInfo_Dirty"></a>

### Dirty


```csharp
public bool? Dirty { get; init; }
```


True when tracked files differ from the commit; null when git could not say.

**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)
