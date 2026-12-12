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

<a id="E2E_Engine_ResolveExpressionOptions_Selector_"></a>
<a id="E2E_Engine_ResolveExpressionOptions_Selector"></a>

### Selector


```csharp
public Func<string, IReadOnlyList<SemanticNode>, IReadOnlyList<SemanticNode>>? Selector { get; init; }
```


Answers a `selector` expression: the nodes the platform-native selector addresses among the candidates, in document
order. Without it a selector is `UNSUPPORTED_CAPABILITY`, since a semantic tree has no selector language of its own.

**Value:** [Func&lt;string, IReadOnlyList&lt;SemanticNode&gt;, IReadOnlyList&lt;SemanticNode&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-3)

<a id="E2E_Engine_ResolveExpressionOptions_TextQuery_"></a>
<a id="E2E_Engine_ResolveExpressionOptions_TextQuery"></a>

### TextQuery


```csharp
public TextQuery TextQuery { get; init; }
```


What a `text` query reads. Default: [NameOrText](/api/E2E.Engine/TextQuery/#E2E_Engine_TextQuery_NameOrText).

**Value:** [TextQuery](/api/E2E.Engine/TextQuery/)
