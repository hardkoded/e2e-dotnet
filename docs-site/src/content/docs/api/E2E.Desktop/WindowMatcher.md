---
title: "WindowMatcher"
description: "Which window WindowAsync finds: the first whose title matches, a string exactly or a Regex. Upstream's WindowMatcher, whose title: string | RegExp is split i..."
editUrl: false
prev: false
next: false
sidebar:
  label: "WindowMatcher"
  hidden: true
---

<a id="E2E_Desktop_WindowMatcher"></a>

Namespace: [E2E.Desktop](/api/E2E.Desktop/)


```csharp
public sealed record WindowMatcher : IEquatable<WindowMatcher>
```


Which window `WindowAsync` finds: the first whose title matches, a string exactly or a [Regex](https://learn.microsoft.com/dotnet/api/system.text.regularexpressions.regex).
Upstream's `WindowMatcher`, whose `title: string | RegExp` is split in two here (.NET-only); set one.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;WindowMatcher&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Desktop/Desktop.cs)

## Properties

<a id="E2E_Desktop_WindowMatcher_Title_"></a>
<a id="E2E_Desktop_WindowMatcher_Title"></a>

### Title


```csharp
public string? Title { get; init; }
```


The exact title.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Desktop_WindowMatcher_TitlePattern_"></a>
<a id="E2E_Desktop_WindowMatcher_TitlePattern"></a>

### TitlePattern


```csharp
public Regex? TitlePattern { get; init; }
```


A pattern the title matches.

**Value:** [Regex](https://learn.microsoft.com/dotnet/api/system.text.regularexpressions.regex)
