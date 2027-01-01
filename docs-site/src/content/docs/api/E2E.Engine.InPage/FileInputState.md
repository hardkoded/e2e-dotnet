---
title: "FileInputState"
description: "What fileInputState answers. Upstream's FileInputState."
editUrl: false
prev: false
next: false
sidebar:
  label: "FileInputState"
  hidden: true
---

<a id="E2E_Engine_InPage_FileInputState"></a>

Namespace: [E2E.Engine.InPage](/api/E2E.Engine.InPage/)


```csharp
public sealed record FileInputState : IEquatable<FileInputState>
```


What `fileInputState` answers. Upstream's `FileInputState`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;FileInputState&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/InPage/NodeOps.cs)

## Properties

<a id="E2E_Engine_InPage_FileInputState_Kind_"></a>
<a id="E2E_Engine_InPage_FileInputState_Kind"></a>

### Kind


```csharp
[JsonPropertyName("kind")]
public string Kind { get; init; }
```


`ready`, `invalid`, or `chooser` for a node that is not a file input.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Engine_InPage_FileInputState_Reason_"></a>
<a id="E2E_Engine_InPage_FileInputState_Reason"></a>

### Reason


```csharp
[JsonPropertyName("reason")]
public string? Reason { get; init; }
```


Why the input does not take the files, for `invalid`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)
