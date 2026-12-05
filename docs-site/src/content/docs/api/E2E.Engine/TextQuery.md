---
title: "TextQuery"
description: "What a text query reads. Upstream's ResolveExpressionOptions.textQuery."
editUrl: false
prev: false
next: false
sidebar:
  label: "TextQuery"
  hidden: true
---

<a id="E2E_Engine_TextQuery"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public enum TextQuery
```


What a `text` query reads. Upstream's `ResolveExpressionOptions.textQuery`.

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/Resolve.cs)

## Fields

<a id="E2E_Engine_TextQuery_NameOrText"></a>

### NameOrText


```csharp
NameOrText = 0
```


What a node shows ([ShownText(SemanticNode)](/api/E2E.Engine/ExpressionResolution/#E2E_Engine_ExpressionResolution_ShownText_E2E_Engine_SemanticNode_)): its text, or its name when it has no text of its own.

**Value:** [TextQuery](./)

<a id="E2E_Engine_TextQuery_Text"></a>

### Text


```csharp
Text = 1
```


The text alone, as a browser's text query does, for a tree that carries every element's text: a field named by its label is then no
second match for the label's words, and a text query scoped to an element whose own text matches answers with that element. A
`filter`'s `hasText` reads the name, the text, and the value either way.

**Value:** [TextQuery](./)
