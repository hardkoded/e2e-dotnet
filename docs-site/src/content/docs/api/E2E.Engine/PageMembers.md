---
title: "PageMembers"
description: "What context shares with every screen of a web target: goto, url, and evaluate, on the tab the owner names. The context's name no screen, so they go to the t..."
editUrl: false
prev: false
next: false
sidebar:
  label: "PageMembers"
  hidden: true
---

<a id="E2E_Engine_PageMembers"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public class PageMembers
```


What `context` shares with every `screen` of a web target: `goto`, `url`, and `evaluate`, on the tab the owner names. The
`context`'s name no screen, so they go to the tab shown; a screen's name that screen's tab. Read as `context.Members<PageMembers>()`.
Upstream's `PageMembers` (`web/src/page-members.ts`), whose `pageMembers` builds them.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Derived:** [WebScreenMembers](/api/E2E.Engine/WebScreenMembers/)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/PageMembers.cs)

## Methods

<a id="E2E_Engine_PageMembers_EvaluateAsync_"></a>
<a id="E2E_Engine_PageMembers_EvaluateAsync__1_System_String_System_Object_System_Threading_CancellationToken_"></a>

### `EvaluateAsync<T>(string, object?, CancellationToken)`


```csharp
public Task<T?> EvaluateAsync<T>(string expression, object? arg, CancellationToken cancellationToken = default)
```


Evaluates a function source in the tab with one JSON-safe argument. Upstream's `evaluate(fn, arg)`.

**Type parameters**

| Name | Description |
| --- | --- |
| `T` |  |

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expression` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `arg` | [object](https://learn.microsoft.com/dotnet/api/system.object) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;T&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Engine_PageMembers_EvaluateAsync__1_System_String_System_Threading_CancellationToken_"></a>

### `EvaluateAsync<T>(string, CancellationToken)`


```csharp
public Task<T?> EvaluateAsync<T>(string expression, CancellationToken cancellationToken = default)
```


Evaluates trusted test code in the tab: an expression, or a function source that is called. The result is plain JSON, deserialized to `T`. A result that nests deeper than 512 levels is read without a depth limit when the target is a `JsonElement`, `object`, or `JsonNode`; a typed target is bounded at 512 levels, so a result nested deeper fails with `EVALUATE_FAILED`. Upstream's `evaluate`.

**Type parameters**

| Name | Description |
| --- | --- |
| `T` |  |

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expression` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;T&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Engine_PageMembers_GotoAsync_"></a>
<a id="E2E_Engine_PageMembers_GotoAsync_System_String_E2E_GotoOptions_System_Threading_CancellationToken_"></a>

### GotoAsync(string, GotoOptions?, CancellationToken)


```csharp
public Task GotoAsync(string url, GotoOptions? options = null, CancellationToken cancellationToken = default)
```


Navigates the tab to `url`, relative to the app's URL, and waits for [WaitUntil](/api/E2E/GotoOptions/#E2E_GotoOptions_WaitUntil) within
[Timeout](/api/E2E/GotoOptions/#E2E_GotoOptions_Timeout); the test timeout bounds it when none is given. Opens the attempt's page when none is open. Upstream's `goto`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `url` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `options` | [GotoOptions](/api/E2E/GotoOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Engine_PageMembers_UrlAsync_"></a>
<a id="E2E_Engine_PageMembers_UrlAsync_System_Threading_CancellationToken_"></a>

### UrlAsync(CancellationToken)


```csharp
public Task<string> UrlAsync(CancellationToken cancellationToken = default)
```


The tab's current URL. Upstream's `url`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)
