---
title: "FileInputKind"
description: "What fileInputKind answers."
editUrl: false
prev: false
next: false
sidebar:
  label: "FileInputKind"
  hidden: true
---

<a id="E2E_Engine_InPage_FileInputKind"></a>

Namespace: [E2E.Engine.InPage](/api/E2E.Engine.InPage/)


```csharp
public sealed record FileInputKind : IEquatable<FileInputKind>
```


What `fileInputKind` answers.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;FileInputKind&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/InPage/NodeOps.cs)

## Properties

<a id="E2E_Engine_InPage_FileInputKind_Directory_"></a>
<a id="E2E_Engine_InPage_FileInputKind_Directory"></a>

### Directory


```csharp
[JsonPropertyName("directory")]
public bool Directory { get; init; }
```


Whether the input takes a directory.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)
