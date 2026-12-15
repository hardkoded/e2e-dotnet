---
title: "BidiContext"
description: "context on a bidi target: the context's tabs, each a screen of its own, and what the browser does, flat on it: context.GotoAsync(), context.CookiesAsync(), c..."
editUrl: false
prev: false
next: false
sidebar:
  label: "BidiContext"
  hidden: true
---

<a id="E2E_Bidi_BidiContext"></a>

Namespace: [E2E.Bidi](/api/E2E.Bidi/)


```csharp
public sealed class BidiContext : WindowContext, IAsyncDisposable
```


`context` on a bidi target: the context's tabs, each a screen of its own, and what the browser does, flat on it:
`context.GotoAsync()`, `context.CookiesAsync()`, `context.Expect.ToHaveUrlAsync()`. The tab calls are left out, since
`ScreensAsync`, `WaitForScreenAsync` and `NewScreenAsync` replace them, and so is `Locator`: `screen.Members<BidiScreenMembers>().Locator()`
queries one tab. Each call is a `context.<method>` step. Upstream's `BidiContext` (`fixtures.ts`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [Context](/api/E2E/Context/) → [WindowContext](/api/E2E/WindowContext/)

**Implements:** [IAsyncDisposable](https://learn.microsoft.com/dotnet/api/system.iasyncdisposable)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E.Bidi/Fixtures.cs)

## Properties

<a id="E2E_Bidi_BidiContext_Expect_"></a>
<a id="E2E_Bidi_BidiContext_Expect"></a>

### Expect


```csharp
public IBidiBrowserExpectation Expect { get; }
```


The matchers of `expect(context)`.

**Value:** [IBidiBrowserExpectation](/api/E2E.Bidi/IBidiBrowserExpectation/)

<a id="E2E_Bidi_BidiContext_Keyboard_"></a>
<a id="E2E_Bidi_BidiContext_Keyboard"></a>

### Keyboard


```csharp
public BidiKeyboard Keyboard { get; }
```


Viewport-level keyboard, for whatever has focus.

**Value:** [BidiKeyboard](/api/E2E.Bidi/BidiKeyboard/)

<a id="E2E_Bidi_BidiContext_Metadata_"></a>
<a id="E2E_Bidi_BidiContext_Metadata"></a>

### Metadata


```csharp
public override BidiMetadata Metadata { get; }
```


The browser the engine launched and the version it reports. Read on each access.

**Value:** [BidiMetadata](/api/E2E.Bidi/BidiMetadata/)

<a id="E2E_Bidi_BidiContext_Mouse_"></a>
<a id="E2E_Bidi_BidiContext_Mouse"></a>

### Mouse


```csharp
public BidiMouse Mouse { get; }
```


Pointer input from test code, in viewport CSS pixels.

**Value:** [BidiMouse](/api/E2E.Bidi/BidiMouse/)

## Methods

<a id="E2E_Bidi_BidiContext_BackAsync_"></a>
<a id="E2E_Bidi_BidiContext_BackAsync_System_Nullable_System_TimeSpan__System_Threading_CancellationToken_"></a>

### BackAsync(TimeSpan?, CancellationToken)


```csharp
public Task BackAsync(TimeSpan? timeout = null, CancellationToken cancellationToken = default)
```


Navigates browser history back once.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `timeout` | [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Bidi_BidiContext_ClearCookiesAsync_"></a>
<a id="E2E_Bidi_BidiContext_ClearCookiesAsync_E2E_Engine_CookieFilter_System_Threading_CancellationToken_"></a>

### ClearCookiesAsync(CookieFilter?, CancellationToken)


```csharp
public Task ClearCookiesAsync(CookieFilter? options = null, CancellationToken cancellationToken = default)
```


Removes matching cookies only; without filters removes every cookie, preserving other storage.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [CookieFilter](/api/E2E.Engine/CookieFilter/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Bidi_BidiContext_CookiesAsync_"></a>
<a id="E2E_Bidi_BidiContext_CookiesAsync_System_Collections_Generic_IReadOnlyList_System_String__System_Threading_CancellationToken_"></a>

### `CookiesAsync(IReadOnlyList<string>, CancellationToken)`


```csharp
public Task<IReadOnlyList<BrowserCookie>> CookiesAsync(IReadOnlyList<string> urls, CancellationToken cancellationToken = default)
```


Returns the cookies a request to `urls` would carry. A relative URL resolves against the base URL.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `urls` | [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;IReadOnlyList&lt;BrowserCookie&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Bidi_BidiContext_CookiesAsync_System_Threading_CancellationToken_"></a>

### CookiesAsync(CancellationToken)


```csharp
public Task<IReadOnlyList<BrowserCookie>> CookiesAsync(CancellationToken cancellationToken = default)
```


Returns every cookie of the context.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;IReadOnlyList&lt;BrowserCookie&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Bidi_BidiContext_EvaluateAsync_"></a>
<a id="E2E_Bidi_BidiContext_EvaluateAsync_System_String_System_Object_System_Threading_CancellationToken_"></a>

### EvaluateAsync(string, object?, CancellationToken)


```csharp
public Task<JsonElement?> EvaluateAsync(string function, object? arg = null, CancellationToken cancellationToken = default)
```


Evaluates trusted test code in the page: a string expression whose value is returned, called first if it is a function, with an optional
JSON-safe argument. Never a secret.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `function` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `arg` | [object](https://learn.microsoft.com/dotnet/api/system.object) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;JsonElement?&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Bidi_BidiContext_ForwardAsync_"></a>
<a id="E2E_Bidi_BidiContext_ForwardAsync_System_Nullable_System_TimeSpan__System_Threading_CancellationToken_"></a>

### ForwardAsync(TimeSpan?, CancellationToken)


```csharp
public Task ForwardAsync(TimeSpan? timeout = null, CancellationToken cancellationToken = default)
```


Navigates browser history forward once.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `timeout` | [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Bidi_BidiContext_GotoAsync_"></a>
<a id="E2E_Bidi_BidiContext_GotoAsync_System_String_E2E_GotoOptions_System_Threading_CancellationToken_"></a>

### GotoAsync(string, GotoOptions?, CancellationToken)


```csharp
public Task GotoAsync(string url, GotoOptions? options = null, CancellationToken cancellationToken = default)
```


Navigates to an allowed URL; completes once the page loaded, or once its DOM is parsed with [DomContentLoaded](/api/E2E/GotoWaitUntil/#E2E_GotoWaitUntil_DomContentLoaded).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `url` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `options` | [GotoOptions](/api/E2E/GotoOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Bidi_BidiContext_OnDialogAsync_"></a>
<a id="E2E_Bidi_BidiContext_OnDialogAsync_E2E_Bidi_DialogHandler_System_Threading_CancellationToken_"></a>

### OnDialogAsync(DialogHandler, CancellationToken)


```csharp
public Task<Func<Task>> OnDialogAsync(DialogHandler handler, CancellationToken cancellationToken = default)
```


Registers a context-scoped dialog handler and returns an unsubscribe function.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `handler` | [DialogHandler](/api/E2E.Bidi/DialogHandler/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;Func&lt;Task&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Bidi_BidiContext_ReloadAsync_"></a>
<a id="E2E_Bidi_BidiContext_ReloadAsync_System_Nullable_System_TimeSpan__System_Threading_CancellationToken_"></a>

### ReloadAsync(TimeSpan?, CancellationToken)


```csharp
public Task ReloadAsync(TimeSpan? timeout = null, CancellationToken cancellationToken = default)
```


Reloads the current document.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `timeout` | [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Bidi_BidiContext_SetCookiesAsync_"></a>
<a id="E2E_Bidi_BidiContext_SetCookiesAsync_System_Collections_Generic_IReadOnlyList_E2E_Engine_BrowserCookie__System_Threading_CancellationToken_"></a>

### `SetCookiesAsync(IReadOnlyList<BrowserCookie>, CancellationToken)`


```csharp
public Task SetCookiesAsync(IReadOnlyList<BrowserCookie> cookies, CancellationToken cancellationToken = default)
```


Sets cookies after URL validation.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cookies` | [IReadOnlyList&lt;BrowserCookie&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Bidi_BidiContext_SetViewportAsync_"></a>
<a id="E2E_Bidi_BidiContext_SetViewportAsync_System_Int32_System_Int32_System_Threading_CancellationToken_"></a>

### SetViewportAsync(int, int, CancellationToken)


```csharp
public Task SetViewportAsync(int width, int height, CancellationToken cancellationToken = default)
```


Sets the viewport size of every tab of the context.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `width` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |
| `height` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Bidi_BidiContext_TitleAsync_"></a>
<a id="E2E_Bidi_BidiContext_TitleAsync_System_Threading_CancellationToken_"></a>

### TitleAsync(CancellationToken)


```csharp
public Task<string> TitleAsync(CancellationToken cancellationToken = default)
```


Returns the current title.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Bidi_BidiContext_UrlAsync_"></a>
<a id="E2E_Bidi_BidiContext_UrlAsync_System_Threading_CancellationToken_"></a>

### UrlAsync(CancellationToken)


```csharp
public Task<string> UrlAsync(CancellationToken cancellationToken = default)
```


Returns the current URL.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Bidi_BidiContext_WaitForUrlAsync_"></a>
<a id="E2E_Bidi_BidiContext_WaitForUrlAsync_E2E_TextMatch_System_Nullable_System_TimeSpan__System_Threading_CancellationToken_"></a>

### WaitForUrlAsync(TextMatch, TimeSpan?, CancellationToken)


```csharp
public Task WaitForUrlAsync(TextMatch url, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
```


Waits for the current URL to match: a string is a URL glob, resolved against the base URL.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `url` | [TextMatch](/api/E2E/TextMatch/) |  |
| `timeout` | [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)
