---
title: "ScreenMatcher"
description: "Picks screens by what a user sees of them. Upstream's ScreenMatcher."
editUrl: false
prev: false
next: false
sidebar:
  label: "ScreenMatcher"
  hidden: true
---

<a id="E2E_ScreenMatcher"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed class ScreenMatcher
```


Picks screens by what a user sees of them. Upstream's `ScreenMatcher`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Run/Context.cs)

## Properties

<a id="E2E_ScreenMatcher_Title_"></a>
<a id="E2E_ScreenMatcher_Title"></a>

### Title


```csharp
public TextMatch? Title { get; init; }
```


A string matches the whole title; a [Regex](https://learn.microsoft.com/dotnet/api/system.text.regularexpressions.regex) tests it.

**Value:** [TextMatch](/api/E2E/TextMatch/)

<a id="E2E_ScreenMatcher_Url_"></a>
<a id="E2E_ScreenMatcher_Url"></a>

### Url


```csharp
public TextMatch? Url { get; init; }
```


A string matches the whole URL; a [Regex](https://learn.microsoft.com/dotnet/api/system.text.regularexpressions.regex) tests it. A screen with no URL, as a desktop window, matches none.

**Value:** [TextMatch](/api/E2E/TextMatch/)
