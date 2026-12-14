---
title: "TextRules"
description: "Whitespace and string matching used by locators. Exact string matches are case-sensitive after whitespace is collapsed. Inexact matches are case-insensitive..."
editUrl: false
prev: false
next: false
sidebar:
  label: "TextRules"
  hidden: true
---

<a id="E2E_Internal_TextRules"></a>

Namespace: [E2E.Internal](/api/E2E.Internal/)


```csharp
public static class TextRules
```


Whitespace and string matching used by locators. Exact string matches are
case-sensitive after whitespace is collapsed. Inexact matches are
case-insensitive substrings, which is how `exact: false` behaves upstream.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/obj/Release/net10.0/System.Text.RegularExpressions.Generator/System.Text.RegularExpressions.Generator.RegexGenerator/RegexGenerator.g.cs)

## Methods

<a id="E2E_Internal_TextRules_Bound_"></a>
<a id="E2E_Internal_TextRules_Bound_System_String_System_Int32_"></a>

### Bound(string, int)


```csharp
public static string Bound(string text, int maxChars)
```


Caps prose at `maxChars`, marking the cut with an ellipsis. A cut never splits a surrogate pair.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `text` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `maxChars` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |

**Returns:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Internal_TextRules_BoundIsAmbiguous_"></a>
<a id="E2E_Internal_TextRules_BoundIsAmbiguous_System_String_System_Int32_"></a>

### BoundIsAmbiguous(string, int)


```csharp
public static bool BoundIsAmbiguous(string text, int maxChars)
```


Upstream's `boundIsAmbiguous`: whether `Bound(text, maxChars)` could equal what `Bound` makes of a different
text: it cuts `text`, or `text` already ends like a cut.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `text` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `maxChars` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |

**Returns:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Internal_TextRules_Collapse_"></a>
<a id="E2E_Internal_TextRules_Collapse_System_String_"></a>

### Collapse(string)


```csharp
public static string Collapse(string text)
```


App text as one line, as upstream's `collapseText` reads it: whitespace collapsed, and a control
character becomes U+FFFD, so app text cannot put it in a prompt.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `text` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Internal_TextRules_Compare_"></a>
<a id="E2E_Internal_TextRules_Compare_System_String_E2E_TextMatch_System_Boolean_System_Boolean_System_Nullable_System_Boolean__"></a>

### Compare(string, TextMatch, bool, bool, bool?)


```csharp
public static bool Compare(string actual, TextMatch expected, bool contains, bool normalize, bool? ignoreCase)
```


The text matcher rule. A pattern is tested anywhere in the subject in both modes. A string
equals, or is contained by, the subject, folding case when `ignoreCase` is true.
`normalize` collapses whitespace on both sides first.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `actual` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `expected` | [TextMatch](/api/E2E/TextMatch/) |  |
| `contains` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) |  |
| `normalize` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) |  |
| `ignoreCase` | [bool?](https://learn.microsoft.com/dotnet/api/system.boolean) |  |

**Returns:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Internal_TextRules_CompileTextMatcher_"></a>
<a id="E2E_Internal_TextRules_CompileTextMatcher_E2E_TextMatch_System_Boolean_"></a>

### CompileTextMatcher(TextMatch, bool)


```csharp
public static Func<string, bool> CompileTextMatcher(TextMatch expected, bool exact = true)
```


Upstream's `compileTextMatcher` with its default comparison, which reads as `MatchesText` does: whitespace
normalized, a string compared whole, or as a case-insensitive substring when `exact` is false.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [TextMatch](/api/E2E/TextMatch/) |  |
| `exact` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) |  |

**Returns:** [Func&lt;string, bool&gt;](https://learn.microsoft.com/dotnet/api/system.func-2)

<a id="E2E_Internal_TextRules_CompileTextMatcher_E2E_TextMatch_System_Boolean_System_Boolean_System_Nullable_System_Boolean__"></a>

### CompileTextMatcher(TextMatch, bool, bool, bool?)


```csharp
public static Func<string, bool> CompileTextMatcher(TextMatch expected, bool contains, bool normalize, bool? ignoreCase)
```


Upstream's `compileTextMatcher`: `Compare` compiled once for a pattern that is tested against many strings
(every node of a tree): the pattern side is normalized here, not on every call.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [TextMatch](/api/E2E/TextMatch/) |  |
| `contains` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) |  |
| `normalize` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) |  |
| `ignoreCase` | [bool?](https://learn.microsoft.com/dotnet/api/system.boolean) |  |

**Returns:** [Func&lt;string, bool&gt;](https://learn.microsoft.com/dotnet/api/system.func-2)

<a id="E2E_Internal_TextRules_Matches_"></a>
<a id="E2E_Internal_TextRules_Matches_System_String_System_String_System_Boolean_"></a>

### Matches(string?, string, bool)


```csharp
public static bool Matches(string? actual, string expected, bool exact)
```


**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `actual` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `expected` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `exact` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) |  |

**Returns:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Internal_TextRules_MatchesText_"></a>
<a id="E2E_Internal_TextRules_MatchesText_System_String_E2E_TextMatch_System_Boolean_"></a>

### MatchesText(string, TextMatch, bool)


```csharp
public static bool MatchesText(string actual, TextMatch expected, bool exact = true)
```


Matches normalized text against a pattern (upstream's `matchesText`): a string is compared exactly, or as a case-insensitive
substring when `exact` is false; a regular expression tests the normalized text.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `actual` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `expected` | [TextMatch](/api/E2E/TextMatch/) |  |
| `exact` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) |  |

**Returns:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)

<a id="E2E_Internal_TextRules_Normalize_"></a>
<a id="E2E_Internal_TextRules_Normalize_System_String_"></a>

### Normalize(string)


```csharp
public static string Normalize(string text)
```


**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `text` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Internal_TextRules_RecordedText_"></a>
<a id="E2E_Internal_TextRules_RecordedText_System_String_System_Func_System_String_System_String__System_Nullable_System_Int32__"></a>

### `RecordedText(string, Func<string, string>, int?)`


```csharp
public static string RecordedText(string text, Func<string, string> redact, int? maxBytes = null)
```


Upstream's `recordedText` (`internal/errors.ts`): text the run records, in the one order that keeps a value out of it. Redact,
strip terminal controls, redact again, then bound. Stripping can join the halves of a value an escape split, so the second redaction
catches it; the first still catches a value the strip itself would mangle. A caller that records raw text goes through here rather than
spelling the order itself.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `text` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `redact` | [Func&lt;string, string&gt;](https://learn.microsoft.com/dotnet/api/system.func-2) |  |
| `maxBytes` | [int?](https://learn.microsoft.com/dotnet/api/system.int32) |  |

**Returns:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Internal_TextRules_SanitizeRecordedText_"></a>
<a id="E2E_Internal_TextRules_SanitizeRecordedText_System_String_"></a>

### SanitizeRecordedText(string)


```csharp
public static string SanitizeRecordedText(string text)
```


Upstream's `sanitizeRecordedText` (`internal/errors.ts`): [SanitizeText(string)](#E2E_Internal_TextRules_SanitizeText_System_String_) that keeps `\r\n` line breaks, for
text the run records (serialized errors and skip reasons). A lone `\r` still becomes U+FFFD, since on a terminal it rewinds the
line and the text after it overwrites the text before.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `text` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Internal_TextRules_SanitizeText_"></a>
<a id="E2E_Internal_TextRules_SanitizeText_System_String_"></a>

### SanitizeText(string)


```csharp
public static string SanitizeText(string text)
```


Upstream's `sanitizeText` (`internal/errors.ts`): strips ANSI escape sequences, then every C0 and C1
control character except tab and newline becomes U+FFFD. Libraries color their own messages; left in, the color codes
reach a report as literal text.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `text` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Internal_TextRules_TruncateUtf8_"></a>
<a id="E2E_Internal_TextRules_TruncateUtf8_System_String_System_Int32_"></a>

### TruncateUtf8(string, int)


```csharp
public static string TruncateUtf8(string text, int maxBytes)
```


Upstream's `truncateUtf8`: cuts the text so its UTF-8 encoding fits `maxBytes`, never inside a character.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `text` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `maxBytes` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |

**Returns:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Internal_TextRules_WithHint_"></a>
<a id="E2E_Internal_TextRules_WithHint_System_String_System_String_"></a>

### WithHint(string, string)


```csharp
public static string WithHint(string message, string hint)
```


Upstream's `withHint`: appends a remedy to a message, as a clause after a one-line message and on its own line after a
multi-line one, so the hint never dangles off a sentence that already ended.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `message` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `hint` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [string](https://learn.microsoft.com/dotnet/api/system.string)
