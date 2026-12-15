---
title: "BidiExpectOptions"
description: "The options of an expect(context) matcher: how long it polls. Upstream's inline { timeout } option bag."
editUrl: false
prev: false
next: false
sidebar:
  label: "BidiExpectOptions"
  hidden: true
---

<a id="E2E_Bidi_BidiExpectOptions"></a>

Namespace: [E2E.Bidi](/api/E2E.Bidi/)


```csharp
public record BidiExpectOptions : IEquatable<BidiExpectOptions>
```


The options of an `expect(context)` matcher: how long it polls. Upstream's inline `{ timeout }` option bag.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;BidiExpectOptions&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

**Derived:** [BidiUrlExpectOptions](/api/E2E.Bidi/BidiUrlExpectOptions/)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Bidi/Fixtures.cs)

## Properties

<a id="E2E_Bidi_BidiExpectOptions_Timeout_"></a>
<a id="E2E_Bidi_BidiExpectOptions_Timeout"></a>

### Timeout


```csharp
public TimeSpan? Timeout { get; init; }
```


How long to poll, instead of the assertion timeout.

**Value:** [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan)
