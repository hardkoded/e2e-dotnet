---
title: "ProjectedNode"
description: "One projected node with what the surface needs to act on it and to answer selector terms."
editUrl: false
prev: false
next: false
sidebar:
  label: "ProjectedNode"
  hidden: true
---

<a id="E2E_Mobile_ProjectedNode"></a>

Namespace: [E2E.Mobile](/api/E2E.Mobile/)


```csharp
public sealed class ProjectedNode
```


One projected node with what the surface needs to act on it and to answer selector terms.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Mobile/RawNode.cs)

## Properties

<a id="E2E_Mobile_ProjectedNode_Id_"></a>
<a id="E2E_Mobile_ProjectedNode_Id"></a>

### Id


```csharp
public required string Id { get; init; }
```


**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_ProjectedNode_Kind_"></a>
<a id="E2E_Mobile_ProjectedNode_Kind"></a>

### Kind


```csharp
public required string Kind { get; init; }
```


The platform element type, lower-cased (`text-field`, `cell`, `navigation-bar`).

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_ProjectedNode_Node_"></a>
<a id="E2E_Mobile_ProjectedNode_Node"></a>

### Node


```csharp
public SemanticNode Node { get; }
```


The node as the contract reports it. Set once its children are projected.

**Value:** [SemanticNode](/api/E2E.Engine/SemanticNode/)

<a id="E2E_Mobile_ProjectedNode_Parent_"></a>
<a id="E2E_Mobile_ProjectedNode_Parent"></a>

### Parent


```csharp
public ProjectedNode? Parent { get; init; }
```


**Value:** [ProjectedNode](./)

<a id="E2E_Mobile_ProjectedNode_Raw_"></a>
<a id="E2E_Mobile_ProjectedNode_Raw"></a>

### Raw


```csharp
public required RawNode Raw { get; init; }
```


**Value:** [RawNode](/api/E2E.Mobile/RawNode/)

<a id="E2E_Mobile_ProjectedNode_Ref_"></a>
<a id="E2E_Mobile_ProjectedNode_Ref"></a>

### Ref


```csharp
public required string Ref { get; init; }
```


The agent-device ref without its `@` prefix; empty for a node the runner cannot act on.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_ProjectedNode_Selector_"></a>
<a id="E2E_Mobile_ProjectedNode_Selector"></a>

### Selector


```csharp
public string? Selector { get; init; }
```


The structural hint for tuned replay policies: an identifier survives relabeling, a label does not anchor. Null without an identifier.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Mobile_ProjectedNode_States_"></a>
<a id="E2E_Mobile_ProjectedNode_States"></a>

### States


```csharp
public IReadOnlyDictionary<string, bool> States { get; init; }
```


The states the platform reported, by name. A state with no entry is unknown, which is not the same
as false: an unchecked switch reports `checked: false`, a node with no such state reports none.
[States](/api/E2E.Engine/SemanticNode/#E2E_Engine_SemanticNode_States) cannot tell the two apart.

**Value:** [IReadOnlyDictionary&lt;string, bool&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2)
