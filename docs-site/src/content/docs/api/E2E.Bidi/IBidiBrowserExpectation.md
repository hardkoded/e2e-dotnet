---
title: "IBidiBrowserExpectation"
description: "The expect(context) matchers. Upstream's BidiBrowserExpectation in fixtures.ts; the C# name takes the interface prefix."
editUrl: false
prev: false
next: false
sidebar:
  label: "IBidiBrowserExpectation"
  hidden: true
---

<a id="E2E_Bidi_IBidiBrowserExpectation"></a>

Namespace: [E2E.Bidi](/api/E2E.Bidi/)


```csharp
public interface IBidiBrowserExpectation
```


The `expect(context)` matchers. Upstream's `BidiBrowserExpectation` in `fixtures.ts`; the C# name takes the interface prefix.

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Bidi/Fixtures.cs)

## Properties

<a id="E2E_Bidi_IBidiBrowserExpectation_Not_"></a>
<a id="E2E_Bidi_IBidiBrowserExpectation_Not"></a>

### Not


```csharp
IBidiBrowserExpectation Not { get; }
```


Inverts the matcher.

**Value:** [IBidiBrowserExpectation](./)

## Methods

<a id="E2E_Bidi_IBidiBrowserExpectation_ToHaveClassAsync_"></a>
<a id="E2E_Bidi_IBidiBrowserExpectation_ToHaveClassAsync_E2E_Locator_E2E_TextMatch_E2E_Bidi_BidiExpectOptions_"></a>

### ToHaveClassAsync(Locator, TextMatch, BidiExpectOptions?)


```csharp
Task ToHaveClassAsync(Locator target, TextMatch expected, BidiExpectOptions? options = null)
```


Waits for the target's `class` attribute to match: a string is the whole normalized class list, a regular expression is tested against it.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `target` | [Locator](/api/E2E/Locator/) |  |
| `expected` | [TextMatch](/api/E2E/TextMatch/) |  |
| `options` | [BidiExpectOptions](/api/E2E.Bidi/BidiExpectOptions/) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Bidi_IBidiBrowserExpectation_ToHaveTitleAsync_"></a>
<a id="E2E_Bidi_IBidiBrowserExpectation_ToHaveTitleAsync_E2E_TextMatch_E2E_Bidi_BidiExpectOptions_"></a>

### ToHaveTitleAsync(TextMatch, BidiExpectOptions?)


```csharp
Task ToHaveTitleAsync(TextMatch expected, BidiExpectOptions? options = null)
```


Waits for the current title to match.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [TextMatch](/api/E2E/TextMatch/) |  |
| `options` | [BidiExpectOptions](/api/E2E.Bidi/BidiExpectOptions/) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Bidi_IBidiBrowserExpectation_ToHaveUrlAsync_"></a>
<a id="E2E_Bidi_IBidiBrowserExpectation_ToHaveUrlAsync_E2E_TextMatch_E2E_Bidi_BidiUrlExpectOptions_"></a>

### ToHaveUrlAsync(TextMatch, BidiUrlExpectOptions?)


```csharp
Task ToHaveUrlAsync(TextMatch expected, BidiUrlExpectOptions? options = null)
```


Waits for the current URL to match.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [TextMatch](/api/E2E/TextMatch/) |  |
| `options` | [BidiUrlExpectOptions](/api/E2E.Bidi/BidiUrlExpectOptions/) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)
