---
title: "SoftScreenExpect"
description: "The screen matchers of ScreenExpect, but an ASSERTION_FAILED or LOCATOR_AMBIGUOUS is kept on the session instead of thrown, as SoftLocatorExpect does."
editUrl: false
prev: false
next: false
sidebar:
  label: "SoftScreenExpect"
  hidden: true
---

<a id="E2E_SoftScreenExpect"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed class SoftScreenExpect
```


The screen matchers of [ScreenExpect](/api/E2E/ScreenExpect/), but an
`ASSERTION_FAILED` or `LOCATOR_AMBIGUOUS` is kept on the session instead of thrown, as [SoftLocatorExpect](/api/E2E/SoftLocatorExpect/) does.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Expect/Soft.cs)

## Properties

<a id="E2E_SoftScreenExpect_Not_"></a>
<a id="E2E_SoftScreenExpect_Not"></a>

### Not


```csharp
public SoftScreenExpect Not { get; }
```


Inverts the matcher, as [Not](/api/E2E/ScreenExpect/#E2E_ScreenExpect_Not). A failure is still kept, not thrown.

**Value:** [SoftScreenExpect](./)

## Methods

<a id="E2E_SoftScreenExpect_ToHaveScreenshotAsync_"></a>
<a id="E2E_SoftScreenExpect_ToHaveScreenshotAsync_E2E_ScreenScreenshotOptions_System_String_"></a>

### ToHaveScreenshotAsync(ScreenScreenshotOptions, string?)


```csharp
public Task ToHaveScreenshotAsync(ScreenScreenshotOptions options, string? callerFile = null)
```


**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [ScreenScreenshotOptions](/api/E2E/ScreenScreenshotOptions/) |  |
| `callerFile` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_SoftScreenExpect_ToHaveScreenshotAsync_System_String_E2E_ScreenScreenshotOptions_System_String_"></a>

### ToHaveScreenshotAsync(string?, ScreenScreenshotOptions?, string?)


```csharp
public Task ToHaveScreenshotAsync(string? name = null, ScreenScreenshotOptions? options = null, string? callerFile = null)
```


**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `name` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `options` | [ScreenScreenshotOptions](/api/E2E/ScreenScreenshotOptions/) |  |
| `callerFile` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_SoftScreenExpect_ToHaveTitleAsync_"></a>
<a id="E2E_SoftScreenExpect_ToHaveTitleAsync_E2E_TextMatch_System_Nullable_System_TimeSpan__System_Threading_CancellationToken_"></a>

### ToHaveTitleAsync(TextMatch, TimeSpan?, CancellationToken)


```csharp
public Task ToHaveTitleAsync(TextMatch expected, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
```


Waits for the screen's title to equal `expected` after whitespace normalization, or to match it: the document's title, or,
on an engine that reports a window title such as Electron or desktop, the OS window's when the document has none. A web tab returns its
document title alone. On a windowed screen (a browser tab, an Electron window, or a desktop window). A screen that is not windowed is
`UNSUPPORTED_CAPABILITY`. Upstream's `expect(screen).toHaveTitle`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [TextMatch](/api/E2E/TextMatch/) |  |
| `timeout` | [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_SoftScreenExpect_ToHaveURLAsync_"></a>
<a id="E2E_SoftScreenExpect_ToHaveURLAsync_System_String_System_Nullable_System_Boolean__System_Nullable_System_TimeSpan__System_Threading_CancellationToken_"></a>

### ToHaveURLAsync(string, bool?, TimeSpan?, CancellationToken)


```csharp
public Task ToHaveURLAsync(string expected, bool? ignoreCase = null, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
```


Waits for the screen's URL to equal `expected`, resolved against the base URL, or to match it. Both sides are compared
normalized, without the URL's text fragment directive (the part after `:~:` in the fragment). `ignoreCase` compares a
string without case and adds the `i` flag to a [Regex](https://learn.microsoft.com/dotnet/api/system.text.regularexpressions.regex); false removes it.
A relative string with no base URL is `APP_URL_REQUIRED` on a target that navigates and `INVALID_ARGUMENT` on one that does not, as on
Electron. A screen whose engine declares no URL is `UNSUPPORTED_CAPABILITY`. Upstream's `expect(screen).toHaveURL`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `ignoreCase` | [bool?](https://learn.microsoft.com/dotnet/api/system.boolean) |  |
| `timeout` | [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_SoftScreenExpect_ToHaveURLAsync_System_Text_RegularExpressions_Regex_System_Nullable_System_Boolean__System_Nullable_System_TimeSpan__System_Threading_CancellationToken_"></a>

### ToHaveURLAsync(Regex, bool?, TimeSpan?, CancellationToken)


```csharp
public Task ToHaveURLAsync(Regex expected, bool? ignoreCase = null, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
```


Waits for the screen's URL to match `expected`, tested against the URL without its text fragment directive.
`ignoreCase` true adds [IgnoreCase](https://learn.microsoft.com/dotnet/api/system.text.regularexpressions.regexoptions#system-text-regularexpressions-regexoptions-ignorecase) to the pattern, and false removes it. See
`ToHaveURLAsync`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [Regex](https://learn.microsoft.com/dotnet/api/system.text.regularexpressions.regex) |  |
| `ignoreCase` | [bool?](https://learn.microsoft.com/dotnet/api/system.boolean) |  |
| `timeout` | [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)
