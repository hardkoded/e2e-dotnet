---
title: "WindowMatcher"
description: "Which window electron.window finds: the first whose title (the document's or the OS window's) and URL match, a string exactly or a regular expression. Upstre..."
editUrl: false
prev: false
next: false
sidebar:
  label: "WindowMatcher"
  hidden: true
---

<a id="E2E_Electron_WindowMatcher"></a>

Namespace: [E2E.Electron](/api/E2E.Electron/)


```csharp
public sealed record WindowMatcher : IEquatable<WindowMatcher>
```


Which window `electron.window` finds: the first whose title (the document's or the OS window's) and URL match, a string exactly or
a regular expression. Upstream's `WindowMatcher` in `fixtures.ts`; upstream's `string | RegExp` is the port's
[TextMatch](/api/E2E/TextMatch/), which converts implicitly from both.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;WindowMatcher&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Electron/Fixtures.cs)

## Properties

<a id="E2E_Electron_WindowMatcher_Title_"></a>
<a id="E2E_Electron_WindowMatcher_Title"></a>

### Title


```csharp
public TextMatch? Title { get; init; }
```


The title to match.

**Value:** [TextMatch](/api/E2E/TextMatch/)

<a id="E2E_Electron_WindowMatcher_Url_"></a>
<a id="E2E_Electron_WindowMatcher_Url"></a>

### Url


```csharp
public TextMatch? Url { get; init; }
```


The URL to match.

**Value:** [TextMatch](/api/E2E/TextMatch/)
