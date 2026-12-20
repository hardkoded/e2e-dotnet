---
title: "TextMatchOptions"
description: "Options shared by the text-matching queries."
editUrl: false
prev: false
next: false
sidebar:
  label: "TextMatchOptions"
  hidden: true
---

<a id="E2E_TextMatchOptions"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public class TextMatchOptions
```


Options shared by the text-matching queries.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Derived:** [RoleOptions](/api/E2E/RoleOptions/)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Locator/TextMatch.cs)

## Properties

<a id="E2E_TextMatchOptions_Exact_"></a>
<a id="E2E_TextMatchOptions_Exact"></a>

### Exact


```csharp
public bool Exact { get; init; }
```


Exact match, the default. `false` is a case-insensitive substring. A [Regex](https://learn.microsoft.com/dotnet/api/system.text.regularexpressions.regex) ignores it.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_TextMatchOptions_Visible_"></a>
<a id="E2E_TextMatchOptions_Visible"></a>

### Visible


```csharp
public bool Visible { get; init; }
```


Drops nodes the platform reports as hidden before the exactly-one rule,
so a visible node with a hidden twin still resolves. On the web, hidden is
what renders: `display: none`, a `visibility` other than
`visible`, and content under `content-visibility: hidden` or a
closed `details` body (all but its first `summary`), shadow and slotted content included; a child that sets
`visibility: visible` under a hidden parent is visible, and an
`aria-hidden` node that paints is visible. A `display: contents` element around a
`<slot>` is visible when an element assigned to the slot is, where Playwright calls it hidden. A closed `details` body
the page's CSS shows through `::details-content` is not hidden, and neither
is content under `content-visibility: hidden` set on an element whose box
skips nothing (`display: contents`, an inline element, a table, a table row,
ruby). An outermost inline `svg` (not one nested in another),
`button`, or `fieldset` makes a box of its own, so content under one still reads hidden.
Everything inside a hidden `iframe` is hidden, cross-origin frames included.
Role queries never match hidden or `aria-hidden` nodes, whatever this says.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)
