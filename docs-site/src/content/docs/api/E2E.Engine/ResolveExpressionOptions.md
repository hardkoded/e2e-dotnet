---
title: "ResolveExpressionOptions"
description: "Options for ResolveExpression: upstream's ResolveExpressionOptions (engine/resolve.ts)."
editUrl: false
prev: false
next: false
sidebar:
  label: "ResolveExpressionOptions"
  hidden: true
---

<a id="E2E_Engine_ResolveExpressionOptions"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed record ResolveExpressionOptions : IEquatable<ResolveExpressionOptions>
```


Options for `ResolveExpression`: upstream's `ResolveExpressionOptions` (`engine/resolve.ts`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;ResolveExpressionOptions&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/Resolve.cs)

## Properties

<a id="E2E_Engine_ResolveExpressionOptions_Custom_"></a>
<a id="E2E_Engine_ResolveExpressionOptions_Custom"></a>

### Custom


```csharp
public CustomResolver? Custom { get; init; }
```


Answers a `custom` expression, the engine's own kind of node (a platform selector, say): the nodes it addresses among the
candidates, in document order. The candidates are the descendants of what the node's scope matches, or the whole range without one;
the third argument resolves another expression (the node's `Source`, say) over the same candidates, within each scope match on its own, merged in document order. Without it a custom node is
`UNSUPPORTED_CAPABILITY`, since a semantic tree knows no engine's own kinds. Upstream's `ResolveExpressionOptions.custom`.

**Value:** [CustomResolver](/api/E2E.Engine/CustomResolver/)

<a id="E2E_Engine_ResolveExpressionOptions_Labels_"></a>
<a id="E2E_Engine_ResolveExpressionOptions_Labels"></a>

### Labels


```csharp
public Func<SemanticNode, IReadOnlyList<string>?>? Labels { get; init; }
```


The labels the reader found for a node (an `aria-label`, an `aria-labelledby` target, a `<label>`), which a
`label` query matches instead of the node's name; null for a node nothing labels. Without it a label query reads the name, and
answers the innermost matches. Upstream's `ResolveExpressionOptions.labels`.

**Value:** [Func&lt;SemanticNode, IReadOnlyList&lt;string&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-2)

<a id="E2E_Engine_ResolveExpressionOptions_Mixed_"></a>
<a id="E2E_Engine_ResolveExpressionOptions_Mixed"></a>

### Mixed


```csharp
public Func<SemanticNode, bool>? Mixed { get; init; }
```


Whether a node's `checked` or `pressed` state is mixed, as an indeterminate checkbox's is on the web. A `role` query
that requires either state matches a mixed node with neither `true` nor `false`, as a browser's role selector does.
Without it every node reads as its boolean state. Upstream's `ResolveExpressionOptions.mixed`.

**Value:** [Func&lt;SemanticNode, bool&gt;](https://learn.microsoft.com/dotnet/api/system.func-2)

<a id="E2E_Engine_ResolveExpressionOptions_OffTree_"></a>
<a id="E2E_Engine_ResolveExpressionOptions_OffTree"></a>

### OffTree


```csharp
public Func<SemanticNode, bool>? OffTree { get; init; }
```


Whether a node is out of the accessibility tree though it may render, as one under `aria-hidden` is on the web. A
`role` query leaves such a node out, as it leaves out a hidden one; every other kind still answers with it, and a
`visible` query keeps it. Without it a role query reads [Hidden](/api/E2E.Engine/SemanticNodeStates/#E2E_Engine_SemanticNodeStates_Hidden) alone. Upstream's
`ResolveExpressionOptions.offTree`.

**Value:** [Func&lt;SemanticNode, bool&gt;](https://learn.microsoft.com/dotnet/api/system.func-2)

<a id="E2E_Engine_ResolveExpressionOptions_RoleHidden_"></a>
<a id="E2E_Engine_ResolveExpressionOptions_RoleHidden"></a>

### RoleHidden


```csharp
public Func<SemanticNode, bool>? RoleHidden { get; init; }
```


Whether a role query leaves a node out as hidden; when given, a `role` query reads it in place of
[Hidden](/api/E2E.Engine/SemanticNodeStates/#E2E_Engine_SemanticNodeStates_Hidden). Upstream's `ResolveExpressionOptions.roleHidden`.

**Value:** [Func&lt;SemanticNode, bool&gt;](https://learn.microsoft.com/dotnet/api/system.func-2)

<a id="E2E_Engine_ResolveExpressionOptions_TextQuery_"></a>
<a id="E2E_Engine_ResolveExpressionOptions_TextQuery"></a>

### TextQuery


```csharp
public TextQuery TextQuery { get; init; }
```


What a `text` query reads. Default: [NameOrText](/api/E2E.Engine/TextQuery/#E2E_Engine_TextQuery_NameOrText).

**Value:** [TextQuery](/api/E2E.Engine/TextQuery/)
