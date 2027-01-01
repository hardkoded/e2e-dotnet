---
title: "WebContext"
description: "The context of a web target: one browser context, its tabs as screens, and what the browser does, flat on it: GotoAsync, CookiesAsync(CancellationToken), Exp..."
editUrl: false
prev: false
next: false
sidebar:
  label: "WebContext"
  hidden: true
---

<a id="E2E_WebContext"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed class WebContext : WindowContext, IAsyncDisposable
```


The context of a web target: one browser context, its tabs as screens, and what the browser does, flat on it: `GotoAsync`,
[CookiesAsync(CancellationToken)](#E2E_WebContext_CookiesAsync_System_Threading_CancellationToken_), `Expect.That(context).ToHaveURLAsync(...)`. [Metadata](#E2E_WebContext_Metadata) names the browser and its
version. Upstream's `WebContext` (`web/fixtures.ts`).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [Context](/api/E2E/Context/) → [WindowContext](/api/E2E/WindowContext/)

**Implements:** [IAsyncDisposable](https://learn.microsoft.com/dotnet/api/system.iasyncdisposable)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Run/WebContext.cs)

## Properties

<a id="E2E_WebContext_Clock_"></a>
<a id="E2E_WebContext_Clock"></a>

### Clock


```csharp
public BrowserClock Clock { get; }
```


Controls time in the attempt's pages. See `Clock`.

**Value:** [BrowserClock](/api/E2E/BrowserClock/)

<a id="E2E_WebContext_Keyboard_"></a>
<a id="E2E_WebContext_Keyboard"></a>

### Keyboard


```csharp
public BrowserKeyboard Keyboard { get; }
```


Viewport-level keyboard, for whatever has focus.

**Value:** [BrowserKeyboard](/api/E2E/BrowserKeyboard/)

<a id="E2E_WebContext_Metadata_"></a>
<a id="E2E_WebContext_Metadata"></a>

### Metadata


```csharp
public override WebMetadata Metadata { get; }
```


The browser and its version. Reads the running browser, and fails with `INVALID_STATE` once the attempt has ended.

**Value:** [WebMetadata](/api/E2E/WebMetadata/)

<a id="E2E_WebContext_Mouse_"></a>
<a id="E2E_WebContext_Mouse"></a>

### Mouse


```csharp
public BrowserMouse Mouse { get; }
```


Direct pointer input from test code, independent of agent observations.

**Value:** [BrowserMouse](/api/E2E/BrowserMouse/)

## Methods

<a id="E2E_WebContext_AddInitScriptAsync_"></a>
<a id="E2E_WebContext_AddInitScriptAsync_E2E_Engine_WebInitScript_System_Object_System_Threading_CancellationToken_"></a>

### AddInitScriptAsync(WebInitScript, object?, CancellationToken)


```csharp
public Task AddInitScriptAsync(WebInitScript script, object? arg, CancellationToken cancellationToken = default)
```


Adds an init script function ([FromFunction(string)](/api/E2E.Engine/WebInitScript/#E2E_Engine_WebInitScript_FromFunction_System_String_)) the
page calls with one JSON-safe argument. Only a function takes an argument.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `script` | [WebInitScript](/api/E2E.Engine/WebInitScript/) |  |
| `arg` | [object](https://learn.microsoft.com/dotnet/api/system.object) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_WebContext_AddInitScriptAsync_E2E_Engine_WebInitScript_System_Threading_CancellationToken_"></a>

### AddInitScriptAsync(WebInitScript, CancellationToken)


```csharp
public Task AddInitScriptAsync(WebInitScript script, CancellationToken cancellationToken = default)
```


Adds an init script: source, a file of it ([FromPath(string)](/api/E2E.Engine/WebInitScript/#E2E_Engine_WebInitScript_FromPath_System_String_)),
or a function the page calls with no argument ([FromFunction(string)](/api/E2E.Engine/WebInitScript/#E2E_Engine_WebInitScript_FromFunction_System_String_)).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `script` | [WebInitScript](/api/E2E.Engine/WebInitScript/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_WebContext_AddInitScriptAsync_System_String_System_Threading_CancellationToken_"></a>

### AddInitScriptAsync(string, CancellationToken)


```csharp
public Task AddInitScriptAsync(string script, CancellationToken cancellationToken = default)
```


Adds JavaScript source every document runs before the page's own, in
every tab and frame, from the next navigation on, for the rest of the attempt.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `script` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_WebContext_BackAsync_"></a>
<a id="E2E_WebContext_BackAsync_System_Threading_CancellationToken_"></a>

### BackAsync(CancellationToken)


```csharp
public Task BackAsync(CancellationToken cancellationToken = default)
```


Navigates the history back once.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_WebContext_ClearCookiesAsync_"></a>
<a id="E2E_WebContext_ClearCookiesAsync_E2E_Engine_CookieFilter_System_Threading_CancellationToken_"></a>

### ClearCookiesAsync(CookieFilter?, CancellationToken)


```csharp
public Task ClearCookiesAsync(CookieFilter? options = null, CancellationToken cancellationToken = default)
```


Removes the cookies matching every filter in `options`. A string matches a field exactly and a regular expression
matches its text (as a .NET regular expression on Chromium; on Firefox and WebKit
Playwright hands the source to the browser, which runs it as JavaScript). With no options it removes every cookie, HttpOnly ones included. Local and session storage stay.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [CookieFilter](/api/E2E.Engine/CookieFilter/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_WebContext_CookiesAsync_"></a>
<a id="E2E_WebContext_CookiesAsync_System_Collections_Generic_IReadOnlyList_System_String__System_Threading_CancellationToken_"></a>

### `CookiesAsync(IReadOnlyList<string>?, CancellationToken)`


```csharp
public Task<IReadOnlyList<BrowserCookie>> CookiesAsync(IReadOnlyList<string>? urls, CancellationToken cancellationToken = default)
```


Returns every cookie of the browser when `urls` is null, or only the cookies a request to any of the
URLs would carry. An empty list returns no cookies. A null entry is `INVALID_ARGUMENT`.
The URL rules are those of `CookiesAsync`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `urls` | [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;IReadOnlyList&lt;BrowserCookie&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_WebContext_CookiesAsync_System_String_System_Threading_CancellationToken_"></a>

### CookiesAsync(string, CancellationToken)


```csharp
public Task<IReadOnlyList<BrowserCookie>> CookiesAsync(string url, CancellationToken cancellationToken = default)
```


Returns only the cookies a request to `url` would carry, matched by domain, path, and `Secure`
(a `Secure` cookie matches `https` URLs, and `http` ones on a loopback host such as `localhost`).
A relative URL resolves against the base URL, as `GotoAsync` resolves it.
Throws `POLICY_DENIED` for an unparseable URL or one that is not `http(s)`, and `APP_URL_REQUIRED` for a
relative URL when the test declares no base URL.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `url` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;IReadOnlyList&lt;BrowserCookie&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_WebContext_CookiesAsync_System_Threading_CancellationToken_"></a>

### CookiesAsync(CancellationToken)


```csharp
public Task<IReadOnlyList<BrowserCookie>> CookiesAsync(CancellationToken cancellationToken = default)
```


Returns every cookie of the browser.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;IReadOnlyList&lt;BrowserCookie&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_WebContext_EmulateMediaAsync_"></a>
<a id="E2E_WebContext_EmulateMediaAsync_E2E_Engine_WebMedia_System_Threading_CancellationToken_"></a>

### EmulateMediaAsync(WebMedia, CancellationToken)


```csharp
public Task EmulateMediaAsync(WebMedia media, CancellationToken cancellationToken = default)
```


Emulates CSS media features on every open tab and every tab opened after them, the app's own included,
for the rest of the attempt, through `App.RestartAsync` and `Context.Storage.ClearAsync`: the page's
`@media` rules and `matchMedia` both read them. A feature left out keeps its value. It works
before the first navigation, so the page loads with them.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `media` | [WebMedia](/api/E2E.Engine/WebMedia/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_WebContext_EvaluateAsync_"></a>
<a id="E2E_WebContext_EvaluateAsync__1_System_String_System_Object_System_Threading_CancellationToken_"></a>

### `EvaluateAsync<T>(string, object?, CancellationToken)`


```csharp
public Task<T?> EvaluateAsync<T>(string expression, object? arg, CancellationToken cancellationToken = default)
```


Evaluates a function source in the page with one JSON-safe argument.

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

<a id="E2E_WebContext_EvaluateAsync__1_System_String_System_Threading_CancellationToken_"></a>

### `EvaluateAsync<T>(string, CancellationToken)`


```csharp
public Task<T?> EvaluateAsync<T>(string expression, CancellationToken cancellationToken = default)
```


Evaluates trusted test code in the page: an expression, or a function
source that is called. The result must be plain JSON, `null` when the code returns nothing, and is deserialized to
`T`. A class instance, such as a `DOMRect` or an element, fails with `INVALID_ARGUMENT`: return
`rect.toJSON()` or the fields you need. An object the result reaches more than once deserializes as equal, separate copies.
A result of more than 268,435,456 values fails with `INVALID_ARGUMENT`, and so does one that holds a shared object and,
written out at each place, takes more than 536,870,912 bytes of JSON or 67,108,864 tokens (values, keys, and closing
brackets). A result that nests deeper than 512 levels is read without a depth limit when the target is a
`JsonElement`, `object`, or `JsonNode`; a typed target is bounded at 512 levels, so a result nested
deeper fails with `EVALUATE_FAILED`. A throwing script fails with `EVALUATE_FAILED`, and so does a page that replaced
a JavaScript built-in (such as `Map`) that the engine's in-page code needs. A script that does not finish within the action
timeout fails with `OPERATION_TIMEOUT`.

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

<a id="E2E_WebContext_ForwardAsync_"></a>
<a id="E2E_WebContext_ForwardAsync_System_Threading_CancellationToken_"></a>

### ForwardAsync(CancellationToken)


```csharp
public Task ForwardAsync(CancellationToken cancellationToken = default)
```


Navigates the history forward once.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_WebContext_FrameLocator_"></a>
<a id="E2E_WebContext_FrameLocator_System_String_"></a>

### FrameLocator(string)


```csharp
public FrameScreen FrameLocator(string selector)
```


Creates a screen query scope inside one iframe: every [Screen](/api/E2E/Screen/) query answers from inside the frame. The frame is the
one element `selector` names; none yet is polled for by an action, and answers no match to a read. Upstream's
`browser.frameLocator`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `selector` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [FrameScreen](/api/E2E/FrameScreen/)

**Exceptions**

| Type | Condition |
| --- | --- |
| [TestException](/api/E2E/TestException/) | `INVALID_LOCATOR`: `selector` is empty. |

<a id="E2E_WebContext_GotoAsync_"></a>
<a id="E2E_WebContext_GotoAsync_System_String_E2E_GotoOptions_System_Threading_CancellationToken_"></a>

### GotoAsync(string, GotoOptions?, CancellationToken)


```csharp
public Task GotoAsync(string url, GotoOptions? options = null, CancellationToken cancellationToken = default)
```


Navigates to `url`, resolved against the base URL like `App.OpenAsync`,
and waits for [WaitUntil](/api/E2E/GotoOptions/#E2E_GotoOptions_WaitUntil) within [Timeout](/api/E2E/GotoOptions/#E2E_GotoOptions_Timeout).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `url` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `options` | [GotoOptions](/api/E2E/GotoOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_WebContext_Locator_"></a>
<a id="E2E_WebContext_Locator_System_String_E2E_BrowserLocatorOptions_"></a>

### Locator(string, BrowserLocatorOptions?)


```csharp
public Locator Locator(string selector, BrowserLocatorOptions? options = null)
```


Creates a web-only locator from a CSS or XPath selector, for a control with no accessible name. Same polling and strictness as any
locator. A selector that captures with `*` before its last part (`*css=article >> text=Hello`) is refused with
`INVALID_LOCATOR` when the locator resolves: narrow with [Filter(Locator)](/api/E2E/Locator/#E2E_Locator_Filter_E2E_Locator_) instead. Upstream's `browser.locator`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `selector` | [string](https://learn.microsoft.com/dotnet/api/system.string) | A CSS or XPath selector. |
| `options` | [BrowserLocatorOptions](/api/E2E/BrowserLocatorOptions/) | Scopes the selector inside another locator. |

**Returns:** [Locator](/api/E2E/Locator/)

**Exceptions**

| Type | Condition |
| --- | --- |
| [TestException](/api/E2E/TestException/) | `INVALID_LOCATOR`: `selector` is empty, or [Within](/api/E2E/BrowserLocatorOptions/#E2E_BrowserLocatorOptions_Within) belongs to another target's screen or another engine session. |

With [Within](/api/E2E/BrowserLocatorOptions/#E2E_BrowserLocatorOptions_Within) the selector runs from each element that locator matches, like Playwright's
`within.locator(selector)`, and inside its frame. The locator matches every element it reaches from any of them, each one time,
in Playwright's order: the matches under the first `Within` match, then the new ones under the next. A position in the selector
(`>> nth=0`) applies to those combined matches, not to each `Within` match. A leading `//`, `:scope`, and
`xpath=..` start at that element. Under a `Within` inside a closed shadow root, a `:scope` combinator on the
root's direct child matches nothing: use `li` or `xpath=./li` there. A `GetByDisplayValue`
locator as `Within` is `UNSUPPORTED_CAPABILITY` when the locator resolves.

<a id="E2E_WebContext_OnDialogAsync_"></a>
<a id="E2E_WebContext_OnDialogAsync_E2E_Engine_DialogHandler_System_Threading_CancellationToken_"></a>

### OnDialogAsync(DialogHandler, CancellationToken)


```csharp
public Task<Func<Task>> OnDialogAsync(DialogHandler handler, CancellationToken cancellationToken = default)
```


Registers a handler for native dialogs, of every tab, for the rest of the attempt, and returns its unsubscribe. The newest
registration answers. A dialog with no handler fails the next step and is dismissed; a handler that returns without calling
[AcceptAsync(string)](/api/E2E.Engine/Dialog/#E2E_Engine_Dialog_AcceptAsync_System_String_) or [DismissAsync()](/api/E2E.Engine/Dialog/#E2E_Engine_Dialog_DismissAsync), or throws, fails the next step with that error, and its
dialog is dismissed. Pass [Accept](/api/E2E.Engine/DialogHandler/#E2E_Engine_DialogHandler_Accept) or [Dismiss](/api/E2E.Engine/DialogHandler/#E2E_Engine_DialogHandler_Dismiss) to answer them all alike.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `handler` | [DialogHandler](/api/E2E.Engine/DialogHandler/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;Func&lt;Task&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_WebContext_OnDialogAsync_System_Func_E2E_Engine_Dialog_System_Threading_Tasks_Task__System_Threading_CancellationToken_"></a>

### `OnDialogAsync(Func<Dialog, Task>, CancellationToken)`


```csharp
public Task<Func<Task>> OnDialogAsync(Func<Dialog, Task> handler, CancellationToken cancellationToken = default)
```


Registers a handler that runs `handler` for each dialog. See `OnDialogAsync`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `handler` | [Func&lt;Dialog, Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-2) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;Func&lt;Task&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_WebContext_ReloadAsync_"></a>
<a id="E2E_WebContext_ReloadAsync_System_Threading_CancellationToken_"></a>

### ReloadAsync(CancellationToken)


```csharp
public Task ReloadAsync(CancellationToken cancellationToken = default)
```


Reloads the current document.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_WebContext_RouteAsync_"></a>
<a id="E2E_WebContext_RouteAsync_E2E_RouteMatcher_System_Func_E2E_WebRoute_System_Threading_Tasks_Task__E2E_RouteOptions_System_Threading_CancellationToken_"></a>

### `RouteAsync(RouteMatcher, Func<WebRoute, Task>, RouteOptions?, CancellationToken)`


```csharp
public Task RouteAsync(RouteMatcher pattern, Func<WebRoute, Task> handler, RouteOptions? options, CancellationToken cancellationToken = default)
```


Adds a network route limited by `options`: [Times](/api/E2E/RouteOptions/#E2E_RouteOptions_Times) answers only the first requests that
match. See `RouteAsync`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `pattern` | [RouteMatcher](/api/E2E/RouteMatcher/) |  |
| `handler` | [Func&lt;WebRoute, Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-2) |  |
| `options` | [RouteOptions](/api/E2E/RouteOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_WebContext_RouteAsync_E2E_RouteMatcher_System_Func_E2E_WebRoute_System_Threading_Tasks_Task__System_Threading_CancellationToken_"></a>

### `RouteAsync(RouteMatcher, Func<WebRoute, Task>, CancellationToken)`


```csharp
public Task RouteAsync(RouteMatcher pattern, Func<WebRoute, Task> handler, CancellationToken cancellationToken = default)
```


Adds a network route for the rest of the attempt, matching a complete URL with
the glob `pattern` that `WaitForResponseAsync`
takes. The route registered last runs first. `handler` must take
exactly one decision on the [WebRoute](/api/E2E/WebRoute/). A handler that takes none,
takes two, or throws fails the next step with that error, and an undecided
request is aborted. A step the handler made fail, such as the `GotoAsync` whose
request it left aborted, fails with the handler's error. A `GotoAsync` whose
request a handler aborted on purpose fails with `ACTION_FAILED`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `pattern` | [RouteMatcher](/api/E2E/RouteMatcher/) |  |
| `handler` | [Func&lt;WebRoute, Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-2) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_WebContext_RouteAsync_System_String_System_Func_E2E_WebRoute_System_Threading_Tasks_Task__E2E_RouteOptions_System_Threading_CancellationToken_"></a>

### `RouteAsync(string, Func<WebRoute, Task>, RouteOptions?, CancellationToken)`


```csharp
public Task RouteAsync(string pattern, Func<WebRoute, Task> handler, RouteOptions? options, CancellationToken cancellationToken = default)
```


Adds a network route limited by `options`: [Times](/api/E2E/RouteOptions/#E2E_RouteOptions_Times) answers only the first requests that
match. See `RouteAsync`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `pattern` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `handler` | [Func&lt;WebRoute, Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-2) |  |
| `options` | [RouteOptions](/api/E2E/RouteOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_WebContext_RouteAsync_System_String_System_Func_E2E_WebRoute_System_Threading_Tasks_Task__System_Threading_CancellationToken_"></a>

### `RouteAsync(string, Func<WebRoute, Task>, CancellationToken)`


```csharp
public Task RouteAsync(string pattern, Func<WebRoute, Task> handler, CancellationToken cancellationToken = default)
```


Adds a network route for the rest of the attempt, matching a complete URL with
the glob `pattern` that `WaitForResponseAsync`
takes. The route registered last runs first. `handler` must take
exactly one decision on the [WebRoute](/api/E2E/WebRoute/). A handler that takes none,
takes two, or throws fails the next step with that error, and an undecided
request is aborted. A step the handler made fail, such as the `GotoAsync` whose
request it left aborted, fails with the handler's error. A `GotoAsync` whose
request a handler aborted on purpose fails with `ACTION_FAILED`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `pattern` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `handler` | [Func&lt;WebRoute, Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-2) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_WebContext_RouteAsync_System_Text_RegularExpressions_Regex_System_Func_E2E_WebRoute_System_Threading_Tasks_Task__E2E_RouteOptions_System_Threading_CancellationToken_"></a>

### `RouteAsync(Regex, Func<WebRoute, Task>, RouteOptions?, CancellationToken)`


```csharp
public Task RouteAsync(Regex pattern, Func<WebRoute, Task> handler, RouteOptions? options, CancellationToken cancellationToken = default)
```


Adds a network route limited by `options`: [Times](/api/E2E/RouteOptions/#E2E_RouteOptions_Times) answers only the first requests that
match. See `RouteAsync`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `pattern` | [Regex](https://learn.microsoft.com/dotnet/api/system.text.regularexpressions.regex) |  |
| `handler` | [Func&lt;WebRoute, Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-2) |  |
| `options` | [RouteOptions](/api/E2E/RouteOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_WebContext_RouteAsync_System_Text_RegularExpressions_Regex_System_Func_E2E_WebRoute_System_Threading_Tasks_Task__System_Threading_CancellationToken_"></a>

### `RouteAsync(Regex, Func<WebRoute, Task>, CancellationToken)`


```csharp
public Task RouteAsync(Regex pattern, Func<WebRoute, Task> handler, CancellationToken cancellationToken = default)
```


Adds a network route for the rest of the attempt, matching a complete URL with
the glob `pattern` that `WaitForResponseAsync`
takes. The route registered last runs first. `handler` must take
exactly one decision on the [WebRoute](/api/E2E/WebRoute/). A handler that takes none,
takes two, or throws fails the next step with that error, and an undecided
request is aborted. A step the handler made fail, such as the `GotoAsync` whose
request it left aborted, fails with the handler's error. A `GotoAsync` whose
request a handler aborted on purpose fails with `ACTION_FAILED`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `pattern` | [Regex](https://learn.microsoft.com/dotnet/api/system.text.regularexpressions.regex) |  |
| `handler` | [Func&lt;WebRoute, Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-2) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_WebContext_SetCookiesAsync_"></a>
<a id="E2E_WebContext_SetCookiesAsync_System_Collections_Generic_IReadOnlyList_E2E_Engine_BrowserCookie__System_Threading_CancellationToken_"></a>

### `SetCookiesAsync(IReadOnlyList<BrowserCookie>, CancellationToken)`


```csharp
public Task SetCookiesAsync(IReadOnlyList<BrowserCookie> cookies, CancellationToken cancellationToken = default)
```


Sets cookies. Each target URL, or the origin a domain cookie is sent to, must pass the URL rule. A relative url resolves against the base URL.
A cookie URL that does not parse, or uses a scheme other than `http:` or `https:` (`about:blank` included),
is `POLICY_DENIED`. A malformed cookie, and on Chromium `SameSite` `None` without an effective `Secure`,
is `INVALID_ARGUMENT`, and then nothing is set.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cookies` | [IReadOnlyList&lt;BrowserCookie&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_WebContext_SetNetworkAsync_"></a>
<a id="E2E_WebContext_SetNetworkAsync_E2E_Engine_WebNetworkState_System_Threading_CancellationToken_"></a>

### SetNetworkAsync(WebNetworkState, CancellationToken)


```csharp
public Task SetNetworkAsync(WebNetworkState state, CancellationToken cancellationToken = default)
```


Takes the browser offline or back online for the rest of the attempt: every tab, every tab opened after, and the
page's service workers. Offline, a request that reaches the network fails as it does with no connection, and
`navigator.onLine` is `false`. A service worker can still answer from its cache. Every attempt starts online.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `state` | [WebNetworkState](/api/E2E.Engine/WebNetworkState/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_WebContext_SetViewportAsync_"></a>
<a id="E2E_WebContext_SetViewportAsync_System_Int32_System_Int32_System_Threading_CancellationToken_"></a>

### SetViewportAsync(int, int, CancellationToken)


```csharp
public Task SetViewportAsync(int width, int height, CancellationToken cancellationToken = default)
```


Sets the viewport size for the rest of the attempt. A negative side fails with `INVALID_ARGUMENT`, and a size the browser rejects leaves the one before.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `width` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |
| `height` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_WebContext_TitleAsync_"></a>
<a id="E2E_WebContext_TitleAsync_System_Threading_CancellationToken_"></a>

### TitleAsync(CancellationToken)


```csharp
public Task<string> TitleAsync(CancellationToken cancellationToken = default)
```


Returns the current title. A page that does not answer within the action timeout fails with `OPERATION_TIMEOUT`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_WebContext_TrackRequestsAsync_"></a>
<a id="E2E_WebContext_TrackRequestsAsync_E2E_RouteMatcher_E2E_TrackRequestsOptions_System_Threading_CancellationToken_"></a>

### TrackRequestsAsync(RouteMatcher, TrackRequestsOptions?, CancellationToken)


```csharp
public Task<RequestTracker> TrackRequestsAsync(RouteMatcher pattern, TrackRequestsOptions? options = null, CancellationToken cancellationToken = default)
```


Records every matching request the attempt's pages send from now until the tracker is stopped, so a test can act first and wait
or count afterwards. It covers every tab, and survives navigation, restart, and reset. Service worker fetches are left out.
A tracker records up to 2,000 requests: further matches are counted but not recorded, so a later wait can fail.
[Clear()](/api/E2E/RequestTracker/#E2E_RequestTracker_Clear) starts a new history.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `pattern` | [RouteMatcher](/api/E2E/RouteMatcher/) |  |
| `options` | [TrackRequestsOptions](/api/E2E/TrackRequestsOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;RequestTracker&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_WebContext_TrackRequestsAsync_E2E_TrackRequestsOptions_System_Threading_CancellationToken_"></a>

### TrackRequestsAsync(TrackRequestsOptions?, CancellationToken)


```csharp
public Task<RequestTracker> TrackRequestsAsync(TrackRequestsOptions? options = null, CancellationToken cancellationToken = default)
```


Records every matching request the attempt's pages send from now until the tracker is stopped, so a test can act first and wait
or count afterwards. It covers every tab, and survives navigation, restart, and reset. Service worker fetches are left out.
A tracker records up to 2,000 requests: further matches are counted but not recorded, so a later wait can fail.
[Clear()](/api/E2E/RequestTracker/#E2E_RequestTracker_Clear) starts a new history.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [TrackRequestsOptions](/api/E2E/TrackRequestsOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;RequestTracker&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_WebContext_TrackRequestsAsync_System_Func_E2E_Engine_WebRequest_System_Boolean__E2E_TrackRequestsOptions_System_Threading_CancellationToken_"></a>

### `TrackRequestsAsync(Func<WebRequest, bool>, TrackRequestsOptions?, CancellationToken)`


```csharp
public Task<RequestTracker> TrackRequestsAsync(Func<WebRequest, bool> filter, TrackRequestsOptions? options = null, CancellationToken cancellationToken = default)
```


Records every matching request the attempt's pages send from now until the tracker is stopped, so a test can act first and wait
or count afterwards. It covers every tab, and survives navigation, restart, and reset. Service worker fetches are left out.
A tracker records up to 2,000 requests: further matches are counted but not recorded, so a later wait can fail.
[Clear()](/api/E2E/RequestTracker/#E2E_RequestTracker_Clear) starts a new history.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `filter` | [Func&lt;WebRequest, bool&gt;](https://learn.microsoft.com/dotnet/api/system.func-2) |  |
| `options` | [TrackRequestsOptions](/api/E2E/TrackRequestsOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;RequestTracker&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_WebContext_TrackRequestsAsync_System_String_E2E_TrackRequestsOptions_System_Threading_CancellationToken_"></a>

### TrackRequestsAsync(string, TrackRequestsOptions?, CancellationToken)


```csharp
public Task<RequestTracker> TrackRequestsAsync(string pattern, TrackRequestsOptions? options = null, CancellationToken cancellationToken = default)
```


Records every matching request the attempt's pages send from now until the tracker is stopped, so a test can act first and wait
or count afterwards. It covers every tab, and survives navigation, restart, and reset. Service worker fetches are left out.
A tracker records up to 2,000 requests: further matches are counted but not recorded, so a later wait can fail.
[Clear()](/api/E2E/RequestTracker/#E2E_RequestTracker_Clear) starts a new history.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `pattern` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `options` | [TrackRequestsOptions](/api/E2E/TrackRequestsOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;RequestTracker&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_WebContext_TrackRequestsAsync_System_Text_RegularExpressions_Regex_E2E_TrackRequestsOptions_System_Threading_CancellationToken_"></a>

### TrackRequestsAsync(Regex, TrackRequestsOptions?, CancellationToken)


```csharp
public Task<RequestTracker> TrackRequestsAsync(Regex pattern, TrackRequestsOptions? options = null, CancellationToken cancellationToken = default)
```


Records every matching request the attempt's pages send from now until the tracker is stopped, so a test can act first and wait
or count afterwards. It covers every tab, and survives navigation, restart, and reset. Service worker fetches are left out.
A tracker records up to 2,000 requests: further matches are counted but not recorded, so a later wait can fail.
[Clear()](/api/E2E/RequestTracker/#E2E_RequestTracker_Clear) starts a new history.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `pattern` | [Regex](https://learn.microsoft.com/dotnet/api/system.text.regularexpressions.regex) |  |
| `options` | [TrackRequestsOptions](/api/E2E/TrackRequestsOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;RequestTracker&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_WebContext_UnrouteAllAsync_"></a>
<a id="E2E_WebContext_UnrouteAllAsync_System_Threading_CancellationToken_"></a>

### UnrouteAllAsync(CancellationToken)


```csharp
public Task UnrouteAllAsync(CancellationToken cancellationToken = default)
```


Removes every route added through this browser. The configured headers stay.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_WebContext_UnrouteAsync_"></a>
<a id="E2E_WebContext_UnrouteAsync_E2E_RouteMatcher_System_Threading_CancellationToken_"></a>

### UnrouteAsync(RouteMatcher, CancellationToken)


```csharp
public Task UnrouteAsync(RouteMatcher pattern, CancellationToken cancellationToken = default)
```


Removes every route added with the same method (case-insensitive) and the same glob, or the same regex source and options. It does
not URL-match registered routes, so a plain URL pattern leaves a method-narrowed route in place.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `pattern` | [RouteMatcher](/api/E2E/RouteMatcher/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_WebContext_UnrouteAsync_System_String_System_Threading_CancellationToken_"></a>

### UnrouteAsync(string, CancellationToken)


```csharp
public Task UnrouteAsync(string pattern, CancellationToken cancellationToken = default)
```


Removes every route added with the same glob.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `pattern` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_WebContext_UnrouteAsync_System_Text_RegularExpressions_Regex_System_Threading_CancellationToken_"></a>

### UnrouteAsync(Regex, CancellationToken)


```csharp
public Task UnrouteAsync(Regex pattern, CancellationToken cancellationToken = default)
```


Removes every route added with a regex of the same source and options.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `pattern` | [Regex](https://learn.microsoft.com/dotnet/api/system.text.regularexpressions.regex) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_WebContext_UrlAsync_"></a>
<a id="E2E_WebContext_UrlAsync_System_Threading_CancellationToken_"></a>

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

<a id="E2E_WebContext_WaitForDownloadAsync_"></a>
<a id="E2E_WebContext_WaitForDownloadAsync_System_Func_System_Threading_Tasks_Task__System_Nullable_System_TimeSpan__System_Threading_CancellationToken_"></a>

### `WaitForDownloadAsync(Func<Task>, TimeSpan?, CancellationToken)`


```csharp
public Task<BrowserDownload> WaitForDownloadAsync(Func<Task> trigger, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
```


Runs `trigger` and resolves with the download it starts. The returned file is the test's own.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `trigger` | [Func&lt;Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-1) |  |
| `timeout` | [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;BrowserDownload&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_WebContext_WaitForDownloadsAsync_"></a>
<a id="E2E_WebContext_WaitForDownloadsAsync_System_Func_System_Threading_Tasks_Task__System_Int32_System_Nullable_System_TimeSpan__System_Threading_CancellationToken_"></a>

### `WaitForDownloadsAsync(Func<Task>, int, TimeSpan?, CancellationToken)`


```csharp
public Task<IReadOnlyList<BrowserDownload>> WaitForDownloadsAsync(Func<Task> trigger, int count, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
```


Runs `trigger` and resolves with the `count` downloads it starts.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `trigger` | [Func&lt;Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-1) |  |
| `count` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |
| `timeout` | [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;IReadOnlyList&lt;BrowserDownload&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_WebContext_WaitForRequestAsync_"></a>
<a id="E2E_WebContext_WaitForRequestAsync_E2E_RouteMatcher_System_Nullable_System_TimeSpan__System_Threading_CancellationToken_"></a>

### WaitForRequestAsync(RouteMatcher, TimeSpan?, CancellationToken)


```csharp
public Task<WebRequest> WaitForRequestAsync(RouteMatcher pattern, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
```


Waits for a request in any tab of one HTTP method whose URL matches, before any response arrives. The method is case-insensitive,
and the URL keeps the glob or [Regex](https://learn.microsoft.com/dotnet/api/system.text.regularexpressions.regex) grammar of the plain overloads. The timeout bounds the match only, and defaults to the action timeout; zero waits for the test timeout.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `pattern` | [RouteMatcher](/api/E2E/RouteMatcher/) |  |
| `timeout` | [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;WebRequest&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_WebContext_WaitForRequestAsync_System_Func_E2E_Engine_WebRequest_System_Boolean__System_Nullable_System_TimeSpan__System_Threading_CancellationToken_"></a>

### `WaitForRequestAsync(Func<WebRequest, bool>, TimeSpan?, CancellationToken)`


```csharp
public Task<WebRequest> WaitForRequestAsync(Func<WebRequest, bool> predicate, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
```


Waits for a request in any tab that `predicate` accepts, before any response arrives. The predicate runs per
request until one returns `true`; throwing fails the wait with the predicate's own error. The timeout bounds the match only, and defaults to the action timeout; zero waits for the test timeout.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `predicate` | [Func&lt;WebRequest, bool&gt;](https://learn.microsoft.com/dotnet/api/system.func-2) |  |
| `timeout` | [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;WebRequest&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_WebContext_WaitForRequestAsync_System_Func_E2E_Engine_WebRequest_System_Threading_Tasks_Task_System_Boolean___System_Nullable_System_TimeSpan__System_Threading_CancellationToken_"></a>

### `WaitForRequestAsync(Func<WebRequest, Task<bool>>, TimeSpan?, CancellationToken)`


```csharp
public Task<WebRequest> WaitForRequestAsync(Func<WebRequest, Task<bool>> predicate, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
```


Waits for a request in any tab that an asynchronous `predicate` accepts, before any response arrives. The
predicate runs per request until one resolves to `true`; throwing fails the wait with the predicate's own error.
The timeout bounds the match only, and defaults to the action timeout; zero waits for the test timeout.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `predicate` | [Func&lt;WebRequest, Task&lt;bool&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-2) |  |
| `timeout` | [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;WebRequest&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_WebContext_WaitForRequestAsync_System_String_System_Nullable_System_TimeSpan__System_Threading_CancellationToken_"></a>

### WaitForRequestAsync(string, TimeSpan?, CancellationToken)


```csharp
public Task<WebRequest> WaitForRequestAsync(string pattern, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
```


Waits for a request in any tab whose complete URL matches the glob `pattern`, and resolves when the page
sends it, before any response arrives. The glob grammar is the one of `WaitForResponseAsync`.
The timeout bounds the match, and defaults to the action timeout; zero waits for the test timeout.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `pattern` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `timeout` | [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;WebRequest&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_WebContext_WaitForRequestAsync_System_Text_RegularExpressions_Regex_System_Nullable_System_TimeSpan__System_Threading_CancellationToken_"></a>

### WaitForRequestAsync(Regex, TimeSpan?, CancellationToken)


```csharp
public Task<WebRequest> WaitForRequestAsync(Regex pattern, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
```


Waits for a request in any tab whose URL matches `pattern`, before any response arrives. The timeout bounds the match only, and defaults to the action timeout; zero waits for the test timeout.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `pattern` | [Regex](https://learn.microsoft.com/dotnet/api/system.text.regularexpressions.regex) |  |
| `timeout` | [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;WebRequest&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_WebContext_WaitForResponseAsync_"></a>
<a id="E2E_WebContext_WaitForResponseAsync_E2E_RouteMatcher_System_Nullable_System_TimeSpan__System_Threading_CancellationToken_"></a>

### WaitForResponseAsync(RouteMatcher, TimeSpan?, CancellationToken)


```csharp
public Task<PageResponse> WaitForResponseAsync(RouteMatcher pattern, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
```


Waits for a response to a request of one HTTP method whose URL matches. The method is case-insensitive, and the URL keeps the glob
or [Regex](https://learn.microsoft.com/dotnet/api/system.text.regularexpressions.regex) grammar of the plain overloads. The timeout bounds the match only, and defaults to the action timeout; zero
waits for the test timeout.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `pattern` | [RouteMatcher](/api/E2E/RouteMatcher/) |  |
| `timeout` | [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;PageResponse&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_WebContext_WaitForResponseAsync_System_Func_E2E_PageResponse_System_Boolean__System_Nullable_System_TimeSpan__System_Threading_CancellationToken_"></a>

### `WaitForResponseAsync(Func<PageResponse, bool>, TimeSpan?, CancellationToken)`


```csharp
public Task<PageResponse> WaitForResponseAsync(Func<PageResponse, bool> predicate, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
```


Waits for a response in any tab that `predicate` accepts. The predicate runs per response until one
returns `true`; throwing fails the wait with the predicate's own error. The timeout bounds the match only, and defaults to
the action timeout; zero waits for the test timeout. A body read inside the predicate is bounded by the wait, not by the action
timeout, and a read of a response the wait passed over that is still running when the wait ends fails with `CANCELLED`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `predicate` | [Func&lt;PageResponse, bool&gt;](https://learn.microsoft.com/dotnet/api/system.func-2) |  |
| `timeout` | [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;PageResponse&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_WebContext_WaitForResponseAsync_System_Func_E2E_PageResponse_System_Threading_Tasks_Task_System_Boolean___System_Nullable_System_TimeSpan__System_Threading_CancellationToken_"></a>

### `WaitForResponseAsync(Func<PageResponse, Task<bool>>, TimeSpan?, CancellationToken)`


```csharp
public Task<PageResponse> WaitForResponseAsync(Func<PageResponse, Task<bool>> predicate, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
```


Waits for a response in any tab that an asynchronous `predicate` accepts. The predicate runs per response until
one resolves to `true`; throwing fails the wait with the predicate's own error. The timeout bounds the match only, and defaults to the action timeout; zero waits for the test timeout.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `predicate` | [Func&lt;PageResponse, Task&lt;bool&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-2) |  |
| `timeout` | [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;PageResponse&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_WebContext_WaitForResponseAsync_System_String_System_Nullable_System_TimeSpan__System_Threading_CancellationToken_"></a>

### WaitForResponseAsync(string, TimeSpan?, CancellationToken)


```csharp
public Task<PageResponse> WaitForResponseAsync(string pattern, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
```


Waits for a response whose complete URL matches the glob `pattern`, in Playwright's URL glob grammar:
`*` matches within one path segment, `**` crosses `/`, `{a,b}` matches either, and `\` escapes the
next character. `?` is a literal, so a query string reads as written, and a string with no wildcard matches that URL
exactly. A relative glob resolves against the base URL, and a character the browser percent-encodes in a URL (non-ASCII text,
a space, `"`, `<`, `>`) matches written as itself. A glob that nests a `{` or leaves one unmatched is
`INVALID_ARGUMENT`. The timeout bounds the match only, and defaults to the action timeout; zero waits for the test timeout.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `pattern` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `timeout` | [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;PageResponse&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_WebContext_WaitForResponseAsync_System_Text_RegularExpressions_Regex_System_Nullable_System_TimeSpan__System_Threading_CancellationToken_"></a>

### WaitForResponseAsync(Regex, TimeSpan?, CancellationToken)


```csharp
public Task<PageResponse> WaitForResponseAsync(Regex pattern, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
```


Waits for a response whose URL matches `pattern`. The timeout bounds the match only, and defaults to the action timeout; zero waits for the test timeout.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `pattern` | [Regex](https://learn.microsoft.com/dotnet/api/system.text.regularexpressions.regex) |  |
| `timeout` | [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;PageResponse&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_WebContext_WaitForURLAsync_"></a>
<a id="E2E_WebContext_WaitForURLAsync_System_String_System_Nullable_System_TimeSpan__System_Threading_CancellationToken_"></a>

### WaitForURLAsync(string, TimeSpan?, CancellationToken)


```csharp
public Task WaitForURLAsync(string url, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
```


Waits until the current URL matches `url`, read as a URL glob: `*` matches within one path segment, `**`
crosses `/`, `{a,b}` matches either, `\` escapes the next character, and `?` is a literal. A relative glob resolves
against the base URL, a string with no wildcard matches the one URL it resolves to, and the empty string matches any URL.
Unlike `ToHaveURLAsync`, which compares a string exactly.
The default timeout is the assertion timeout; zero waits for the test timeout.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `url` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `timeout` | [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_WebContext_WaitForURLAsync_System_Text_RegularExpressions_Regex_System_Nullable_System_TimeSpan__System_Threading_CancellationToken_"></a>

### WaitForURLAsync(Regex, TimeSpan?, CancellationToken)


```csharp
public Task WaitForURLAsync(Regex pattern, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
```


Waits until the current URL matches `pattern`. The default timeout is the assertion timeout; zero waits for the test timeout.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `pattern` | [Regex](https://learn.microsoft.com/dotnet/api/system.text.regularexpressions.regex) |  |
| `timeout` | [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)
