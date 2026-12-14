---
title: "BidiScreenMembers"
description: "What a bidi target adds to each screen: url, goto, and evaluate as context has them, on that screen's tab, and selector queries: locator and frameLocator. Up..."
editUrl: false
prev: false
next: false
sidebar:
  label: "BidiScreenMembers"
  hidden: true
---

<a id="E2E_Bidi_BidiScreenMembers"></a>

Namespace: [E2E.Bidi](/api/E2E.Bidi/)


```csharp
public sealed class BidiScreenMembers
```


What a bidi target adds to each screen: `url`, `goto`, and `evaluate` as `context` has them, on that screen's tab, and
selector queries: `locator` and `frameLocator`. Upstream's `BidiScreenMembers` (`fixtures.ts`), built by
`screenMembers` in `page-members.ts`. Upstream's harness copies these onto the core screen; C# objects take no members at run
time, so a test reads them as `screen.Members<BidiScreenMembers>()`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Bidi/PageMembers.cs)

## Methods

<a id="E2E_Bidi_BidiScreenMembers_EvaluateAsync_"></a>
<a id="E2E_Bidi_BidiScreenMembers_EvaluateAsync_System_String_System_Object_System_Threading_CancellationToken_"></a>

### EvaluateAsync(string, object?, CancellationToken)


```csharp
public Task<JsonElement?> EvaluateAsync(string function, object? arg = null, CancellationToken cancellationToken = default)
```


Evaluates trusted test code in this screen's page. Upstream's `evaluate()`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `function` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `arg` | [object](https://learn.microsoft.com/dotnet/api/system.object) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;JsonElement?&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Bidi_BidiScreenMembers_FrameLocator_"></a>
<a id="E2E_Bidi_BidiScreenMembers_FrameLocator_System_String_"></a>

### FrameLocator(string)


```csharp
public FrameScreen FrameLocator(string selector)
```


Creates a screen query scope inside one iframe of this screen. Upstream's `frameLocator()`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `selector` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [FrameScreen](/api/E2E/FrameScreen/)

<a id="E2E_Bidi_BidiScreenMembers_GotoAsync_"></a>
<a id="E2E_Bidi_BidiScreenMembers_GotoAsync_System_String_E2E_GotoOptions_System_Threading_CancellationToken_"></a>

### GotoAsync(string, GotoOptions?, CancellationToken)


```csharp
public Task GotoAsync(string url, GotoOptions? options = null, CancellationToken cancellationToken = default)
```


Navigates this screen's tab to an allowed URL. Upstream's `goto()`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `url` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `options` | [GotoOptions](/api/E2E/GotoOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Bidi_BidiScreenMembers_Locator_"></a>
<a id="E2E_Bidi_BidiScreenMembers_Locator_System_String_"></a>

### Locator(string)


```csharp
public Locator Locator(string selector)
```


Creates a CSS or XPath locator on this screen. Upstream's `locator()`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `selector` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [Locator](/api/E2E/Locator/)

<a id="E2E_Bidi_BidiScreenMembers_UrlAsync_"></a>
<a id="E2E_Bidi_BidiScreenMembers_UrlAsync_System_Threading_CancellationToken_"></a>

### UrlAsync(CancellationToken)


```csharp
public Task<string> UrlAsync(CancellationToken cancellationToken = default)
```


The page's current URL. Upstream's `url()`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)
