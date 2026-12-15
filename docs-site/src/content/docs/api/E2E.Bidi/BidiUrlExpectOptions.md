---
title: "BidiUrlExpectOptions"
description: "The options of toHaveURL. Upstream's inline { ignoreCase, timeout } option bag."
editUrl: false
prev: false
next: false
sidebar:
  label: "BidiUrlExpectOptions"
  hidden: true
---

<a id="E2E_Bidi_BidiUrlExpectOptions"></a>

Namespace: [E2E.Bidi](/api/E2E.Bidi/)


```csharp
public sealed record BidiUrlExpectOptions : BidiExpectOptions, IEquatable<BidiExpectOptions>, IEquatable<BidiUrlExpectOptions>
```


The options of `toHaveURL`. Upstream's inline `{ ignoreCase, timeout }` option bag.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [BidiExpectOptions](/api/E2E.Bidi/BidiExpectOptions/)

**Implements:** [IEquatable&lt;BidiExpectOptions&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [IEquatable&lt;BidiUrlExpectOptions&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Bidi/Fixtures.cs)

## Properties

<a id="E2E_Bidi_BidiUrlExpectOptions_IgnoreCase_"></a>
<a id="E2E_Bidi_BidiUrlExpectOptions_IgnoreCase"></a>

### IgnoreCase


```csharp
public bool? IgnoreCase { get; init; }
```


Compares a string case-insensitively and adds the `i` flag to a regular expression; `false` removes it.

**Value:** [bool?](https://learn.microsoft.com/dotnet/api/system.boolean)
