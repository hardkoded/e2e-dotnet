---
title: "CustomResolver"
description: "The type of Custom: a custom node, the candidates it searches, and a function that resolves another expression over the same range. .NET-only: C# names the f..."
editUrl: false
prev: false
next: false
sidebar:
  label: "CustomResolver"
  hidden: true
---

<a id="E2E_Engine_CustomResolver"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public delegate IReadOnlyList<SemanticNode> CustomResolver(LocatorExpression expression, IReadOnlyList<SemanticNode> candidates, Func<LocatorExpression, IReadOnlyList<SemanticNode>> resolve)
```


The type of [Custom](/api/E2E.Engine/ResolveExpressionOptions/#E2E_Engine_ResolveExpressionOptions_Custom): a custom node, the candidates it searches, and a function that resolves another
expression over the same range. .NET-only: C# names the function type TypeScript writes inline.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expression` | [LocatorExpression](/api/E2E/LocatorExpression/) |  |
| `candidates` | [IReadOnlyList&lt;SemanticNode&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1) |  |
| `resolve` | [Func&lt;LocatorExpression, IReadOnlyList&lt;SemanticNode&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-2) |  |

**Returns:** [IReadOnlyList&lt;SemanticNode&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/Resolve.cs)
