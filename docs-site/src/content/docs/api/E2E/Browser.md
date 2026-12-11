---
title: "Browser"
description: "The browser the attempt drives, showing one active tab. Navigation, reads, Locator, FrameLocator(string), EvaluateAsync<T>, WaitForResponseAsync, WaitForRequ..."
editUrl: false
prev: false
next: false
sidebar:
  label: "Browser"
  hidden: true
---

<a id="E2E_Browser"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed class Browser
```


The browser the attempt drives, showing one active tab. Navigation, reads, `Locator`, [FrameLocator(string)](#E2E_Browser_FrameLocator_System_String_),
`EvaluateAsync&lt;T&gt;`, `WaitForResponseAsync`, `WaitForRequestAsync`,
`WaitForDownloadAsync`, the keyboard and mouse, `Expect(browser)`, and the screen act on the active tab; cookies, routes,
and dialog handlers cover the whole browser, every tab included. A tab the app opens (a `target="_blank"` link,
`window.open`) joins [Tabs()](#E2E_Browser_Tabs) but does not become active on its own: `WaitForPopupAsync` makes the tab its trigger
opens active, and [ActivateAsync(CancellationToken)](/api/E2E/BrowserTab/#E2E_BrowserTab_ActivateAsync_System_Threading_CancellationToken_) any other. When the active tab closes, the tab that opened it is active again.
It needs an engine
session that implements [IBrowserSession](/api/E2E.Engine/IBrowserSession/), such as
[WebEngine](/api/E2E.Engine/WebEngine/); on any other engine each member fails with
`UNSUPPORTED_CAPABILITY`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Run/Browser.cs)

## Properties

<a id="E2E_Browser_Clock_"></a>
<a id="E2E_Browser_Clock"></a>

### Clock


```csharp
public BrowserClock Clock { get; }
```


Controls time in the attempt's pages, as Playwright's `page.clock` does: `Date`, timers, and `requestAnimationFrame`
in every tab and frame, the ones the app opens included. It covers the whole browser, survives navigation, `App.RestartAsync`,
and `App.ClearStateAsync`, and ends with the attempt.

**Value:** [BrowserClock](/api/E2E/BrowserClock/)

<a id="E2E_Browser_Keyboard_"></a>
<a id="E2E_Browser_Keyboard"></a>

### Keyboard


```csharp
public BrowserKeyboard Keyboard { get; }
```


Viewport-level keyboard, for whatever has focus.

**Value:** [BrowserKeyboard](/api/E2E/BrowserKeyboard/)

<a id="E2E_Browser_Mouse_"></a>
<a id="E2E_Browser_Mouse"></a>

### Mouse


```csharp
public BrowserMouse Mouse { get; }
```


Direct pointer input from test code, independent of agent observations.

**Value:** [BrowserMouse](/api/E2E/BrowserMouse/)

<a id="E2E_Browser_Name_"></a>
<a id="E2E_Browser_Name"></a>

### Name


```csharp
public BrowserName Name { get; }
```


The browser the attempt drives, as the driver names it: the `WebEngineOptions.BrowserName` value, and
[Chromium](/api/E2E.Engine/BrowserName/#E2E_Engine_BrowserName_Chromium) for every browser the engine attaches to over CDP (`Connect`, a provider), whatever it is.
It touches no page and takes no timeout. A browser kept past its attempt fails with `INVALID_STATE`.

**Value:** [BrowserName](/api/E2E.Engine/BrowserName/)

<a id="E2E_Browser_Version_"></a>
<a id="E2E_Browser_Version"></a>

### Version


```csharp
public string Version { get; }
```


The version the running browser reports, such as `159.0.8154.6`: for an attached or hosted one, what its CDP endpoint reports.
The target's `UserAgent` does not change it. A browser kept past its attempt fails with `INVALID_STATE`.

**Value:** [string](https://learn.microsoft.com/dotnet/api/system.string)

## Methods

<a id="E2E_Browser_AddInitScriptAsync_"></a>
<a id="E2E_Browser_AddInitScriptAsync_E2E_Engine_WebInitScript_System_Object_System_Threading_CancellationToken_"></a>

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

<a id="E2E_Browser_AddInitScriptAsync_E2E_Engine_WebInitScript_System_Threading_CancellationToken_"></a>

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

<a id="E2E_Browser_AddInitScriptAsync_System_String_System_Threading_CancellationToken_"></a>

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

<a id="E2E_Browser_BackAsync_"></a>
<a id="E2E_Browser_BackAsync_System_Threading_CancellationToken_"></a>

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

<a id="E2E_Browser_ClearCookiesAsync_"></a>
<a id="E2E_Browser_ClearCookiesAsync_E2E_Engine_CookieFilter_System_Threading_CancellationToken_"></a>

### ClearCookiesAsync(CookieFilter?, CancellationToken)


```csharp
public Task ClearCookiesAsync(CookieFilter? options = null, CancellationToken cancellationToken = default)
```


Removes the cookies matching every filter in `options`. A string matches a field exactly and a regular expression
matches its text (Playwright hands the source to the browser, which runs it as JavaScript). With no options it removes every cookie, HttpOnly ones included. Local and session storage stay.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [CookieFilter](/api/E2E.Engine/CookieFilter/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Browser_CookiesAsync_"></a>
<a id="E2E_Browser_CookiesAsync_System_Collections_Generic_IReadOnlyList_System_String__System_Threading_CancellationToken_"></a>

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

<a id="E2E_Browser_CookiesAsync_System_String_System_Threading_CancellationToken_"></a>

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

<a id="E2E_Browser_CookiesAsync_System_Threading_CancellationToken_"></a>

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

<a id="E2E_Browser_EmulateMediaAsync_"></a>
<a id="E2E_Browser_EmulateMediaAsync_E2E_Engine_WebMedia_System_Threading_CancellationToken_"></a>

### EmulateMediaAsync(WebMedia, CancellationToken)


```csharp
public Task EmulateMediaAsync(WebMedia media, CancellationToken cancellationToken = default)
```


Emulates CSS media features on every open tab and every tab opened after them, the app's own included,
for the rest of the attempt, through `App.RestartAsync` and `App.ClearStateAsync`: the page's
`@media` rules and `matchMedia` both read them. A feature left out keeps its value. It works
before the first navigation, so the page loads with them.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `media` | [WebMedia](/api/E2E.Engine/WebMedia/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Browser_EvaluateAsync_"></a>
<a id="E2E_Browser_EvaluateAsync__1_System_String_System_Object_System_Threading_CancellationToken_"></a>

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

<a id="E2E_Browser_EvaluateAsync__1_System_String_System_Threading_CancellationToken_"></a>

### `EvaluateAsync<T>(string, CancellationToken)`


```csharp
public Task<T?> EvaluateAsync<T>(string expression, CancellationToken cancellationToken = default)
```


Evaluates trusted test code in the page: an expression, or a function
source that is called. The result must be plain JSON, `null` when the code returns nothing, and is deserialized to
`T`. A class instance, such as a `DOMRect` or an element, fails with `INVALID_ARGUMENT`: return
`rect.toJSON()` or the fields you need. A throwing script fails with `EVALUATE_FAILED`, and so does a page that replaced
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

<a id="E2E_Browser_ForwardAsync_"></a>
<a id="E2E_Browser_ForwardAsync_System_Threading_CancellationToken_"></a>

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

<a id="E2E_Browser_FrameLocator_"></a>
<a id="E2E_Browser_FrameLocator_System_String_"></a>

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

<a id="E2E_Browser_GotoAsync_"></a>
<a id="E2E_Browser_GotoAsync_System_String_E2E_GotoOptions_System_Threading_CancellationToken_"></a>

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

<a id="E2E_Browser_Locator_"></a>
<a id="E2E_Browser_Locator_System_String_E2E_BrowserLocatorOptions_"></a>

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

<a id="E2E_Browser_NewTabAsync_"></a>
<a id="E2E_Browser_NewTabAsync_System_Threading_CancellationToken_"></a>

### NewTabAsync(CancellationToken)


```csharp
public Task<BrowserTab> NewTabAsync(CancellationToken cancellationToken = default)
```


Opens a blank tab in the same browser context, sharing its cookies and storage, and makes it the active tab.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;BrowserTab&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Browser_OnDialogAsync_"></a>
<a id="E2E_Browser_OnDialogAsync_E2E_Engine_DialogHandler_System_Threading_CancellationToken_"></a>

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

<a id="E2E_Browser_OnDialogAsync_System_Func_E2E_Engine_Dialog_System_Threading_Tasks_Task__System_Threading_CancellationToken_"></a>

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

<a id="E2E_Browser_ReloadAsync_"></a>
<a id="E2E_Browser_ReloadAsync_System_Threading_CancellationToken_"></a>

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

<a id="E2E_Browser_RouteAsync_"></a>
<a id="E2E_Browser_RouteAsync_E2E_RouteMatcher_System_Func_E2E_WebRoute_System_Threading_Tasks_Task__System_Threading_CancellationToken_"></a>

### `RouteAsync(RouteMatcher, Func<WebRoute, Task>, CancellationToken)`


```csharp
public Task RouteAsync(RouteMatcher pattern, Func<WebRoute, Task> handler, CancellationToken cancellationToken = default)
```


Adds a network route narrowed to one HTTP method. The method is case-insensitive and matches exactly that method: `GET` does
not answer `HEAD`. A request of another method steps aside for the routes registered before this one, and then for the
network, as if the URL had not matched. See `RouteAsync`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `pattern` | [RouteMatcher](/api/E2E/RouteMatcher/) |  |
| `handler` | [Func&lt;WebRoute, Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-2) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Browser_RouteAsync_System_String_System_Func_E2E_WebRoute_System_Threading_Tasks_Task__System_Threading_CancellationToken_"></a>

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

<a id="E2E_Browser_RouteAsync_System_Text_RegularExpressions_Regex_System_Func_E2E_WebRoute_System_Threading_Tasks_Task__System_Threading_CancellationToken_"></a>

### `RouteAsync(Regex, Func<WebRoute, Task>, CancellationToken)`


```csharp
public Task RouteAsync(Regex pattern, Func<WebRoute, Task> handler, CancellationToken cancellationToken = default)
```


Adds a network route for the URLs `pattern` matches. See `RouteAsync`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `pattern` | [Regex](https://learn.microsoft.com/dotnet/api/system.text.regularexpressions.regex) |  |
| `handler` | [Func&lt;WebRoute, Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-2) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Browser_SetCookiesAsync_"></a>
<a id="E2E_Browser_SetCookiesAsync_System_Collections_Generic_IReadOnlyList_E2E_Engine_BrowserCookie__System_Threading_CancellationToken_"></a>

### `SetCookiesAsync(IReadOnlyList<BrowserCookie>, CancellationToken)`


```csharp
public Task SetCookiesAsync(IReadOnlyList<BrowserCookie> cookies, CancellationToken cancellationToken = default)
```


Sets cookies. Each target URL, or the origin a domain cookie is sent to, must pass the URL rule. A relative url resolves against the base URL.
A cookie URL that does not parse, or uses a scheme other than `http:` or `https:` (`about:blank` included),
is `POLICY_DENIED`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cookies` | [IReadOnlyList&lt;BrowserCookie&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Browser_SetViewportAsync_"></a>
<a id="E2E_Browser_SetViewportAsync_System_Int32_System_Int32_System_Threading_CancellationToken_"></a>

### SetViewportAsync(int, int, CancellationToken)


```csharp
public Task SetViewportAsync(int width, int height, CancellationToken cancellationToken = default)
```


Sets the viewport size for the rest of the attempt.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `width` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |
| `height` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Browser_Tabs_"></a>
<a id="E2E_Browser_Tabs"></a>

### Tabs()


```csharp
public IReadOnlyList<BrowserTab> Tabs()
```


Returns the open tabs, in the order they opened.

**Returns:** [IReadOnlyList&lt;BrowserTab&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Browser_TitleAsync_"></a>
<a id="E2E_Browser_TitleAsync_System_Threading_CancellationToken_"></a>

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

<a id="E2E_Browser_UnrouteAllAsync_"></a>
<a id="E2E_Browser_UnrouteAllAsync_System_Threading_CancellationToken_"></a>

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

<a id="E2E_Browser_UnrouteAsync_"></a>
<a id="E2E_Browser_UnrouteAsync_E2E_RouteMatcher_System_Threading_CancellationToken_"></a>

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

<a id="E2E_Browser_UnrouteAsync_System_String_System_Threading_CancellationToken_"></a>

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

<a id="E2E_Browser_UnrouteAsync_System_Text_RegularExpressions_Regex_System_Threading_CancellationToken_"></a>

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

<a id="E2E_Browser_UrlAsync_"></a>
<a id="E2E_Browser_UrlAsync_System_Threading_CancellationToken_"></a>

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

<a id="E2E_Browser_WaitForDownloadAsync_"></a>
<a id="E2E_Browser_WaitForDownloadAsync_System_Func_System_Threading_Tasks_Task__System_Nullable_System_TimeSpan__System_Threading_CancellationToken_"></a>

### `WaitForDownloadAsync(Func<Task>, TimeSpan?, CancellationToken)`


```csharp
public Task<BrowserDownload> WaitForDownloadAsync(Func<Task> trigger, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
```


Runs `trigger` and waits for the download it starts, within `timeout` (the action timeout by
default; zero waits for the test timeout). The returned file is the test's own ([Path](/api/E2E.Engine/BrowserDownload/#E2E_Engine_BrowserDownload_Path) is its absolute path) and is deleted when the test's context closes; the engine reports the finished download to the attempt, which keeps its own copy as a `downloads/NNN.ext` artifact of this step. The copy of a text download
(`text/*` or `application/json`) is scanned against the session's secrets before it is written when the session holds any, and the report
labels it `complete`; any other download stays as the app served it, `incomplete`. A trigger that
throws fails the call with its own error, and one that starts no download fails with `ACTION_FAILED`, naming the wait and
how long the trigger took.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `trigger` | [Func&lt;Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-1) |  |
| `timeout` | [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;BrowserDownload&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Browser_WaitForDownloadsAsync_"></a>
<a id="E2E_Browser_WaitForDownloadsAsync_System_Func_System_Threading_Tasks_Task__System_Int32_System_Nullable_System_TimeSpan__System_Threading_CancellationToken_"></a>

### `WaitForDownloadsAsync(Func<Task>, int, TimeSpan?, CancellationToken)`


```csharp
public Task<IReadOnlyList<BrowserDownload>> WaitForDownloadsAsync(Func<Task> trigger, int count, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
```


Runs `trigger` once and waits for the first `count` downloads it starts, within
`timeout` (the action timeout by default; zero waits for the test timeout), and returns them in start order. Each returned file is the test's own, deleted when the test's context closes; the report keeps a copy of each as its own
`downloads/NNN.ext` artifact of this step, and the copy of a text download is scanned against the session's secrets
as `WaitForDownloadAsync` does. One timeout bounds the start, completion and
save of every file. When fewer start in time the call fails with `ACTION_FAILED` naming both counts; extra downloads are
ignored. A `count` below one fails with `INVALID_ARGUMENT` before the trigger runs. A trigger that throws
fails the call with its own error.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `trigger` | [Func&lt;Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-1) |  |
| `count` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |
| `timeout` | [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;IReadOnlyList&lt;BrowserDownload&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Browser_WaitForPopupAsync_"></a>
<a id="E2E_Browser_WaitForPopupAsync_System_Func_System_Threading_Tasks_Task__System_Nullable_System_TimeSpan__System_Threading_CancellationToken_"></a>

### `WaitForPopupAsync(Func<Task>, TimeSpan?, CancellationToken)`


```csharp
public Task<BrowserTab> WaitForPopupAsync(Func<Task> trigger, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
```


Runs `trigger` and waits for the tab it opens, then returns that tab once it is the active tab, within
`timeout` (the action timeout by default; zero waits for the test timeout). The wait takes the first tab the app opens
after it starts, which can be one an earlier action opened whose page loaded only now. A trigger that throws fails the call with its own
error, and no tab within the timeout fails with `ACTION_FAILED`, naming the page when a tab was still loading it.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `trigger` | [Func&lt;Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-1) |  |
| `timeout` | [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;BrowserTab&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Browser_WaitForRequestAsync_"></a>
<a id="E2E_Browser_WaitForRequestAsync_E2E_RouteMatcher_System_Nullable_System_TimeSpan__System_Threading_CancellationToken_"></a>

### WaitForRequestAsync(RouteMatcher, TimeSpan?, CancellationToken)


```csharp
public Task<WebRequest> WaitForRequestAsync(RouteMatcher pattern, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
```


Waits for a request of one HTTP method whose URL matches. See `WaitForResponseAsync`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `pattern` | [RouteMatcher](/api/E2E/RouteMatcher/) |  |
| `timeout` | [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;WebRequest&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Browser_WaitForRequestAsync_System_Func_E2E_Engine_WebRequest_System_Boolean__System_Nullable_System_TimeSpan__System_Threading_CancellationToken_"></a>

### `WaitForRequestAsync(Func<WebRequest, bool>, TimeSpan?, CancellationToken)`


```csharp
public Task<WebRequest> WaitForRequestAsync(Func<WebRequest, bool> predicate, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
```


Waits for a request that `predicate` accepts. Predicate matching and errors work as in `WaitForResponseAsync`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `predicate` | [Func&lt;WebRequest, bool&gt;](https://learn.microsoft.com/dotnet/api/system.func-2) |  |
| `timeout` | [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;WebRequest&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Browser_WaitForRequestAsync_System_Func_E2E_Engine_WebRequest_System_Threading_Tasks_Task_System_Boolean___System_Nullable_System_TimeSpan__System_Threading_CancellationToken_"></a>

### `WaitForRequestAsync(Func<WebRequest, Task<bool>>, TimeSpan?, CancellationToken)`


```csharp
public Task<WebRequest> WaitForRequestAsync(Func<WebRequest, Task<bool>> predicate, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
```


Waits for a request that an asynchronous `predicate` accepts.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `predicate` | [Func&lt;WebRequest, Task&lt;bool&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-2) |  |
| `timeout` | [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;WebRequest&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Browser_WaitForRequestAsync_System_String_System_Nullable_System_TimeSpan__System_Threading_CancellationToken_"></a>

### WaitForRequestAsync(string, TimeSpan?, CancellationToken)


```csharp
public Task<WebRequest> WaitForRequestAsync(string pattern, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
```


Waits for a request on the active tab whose complete URL matches the glob `pattern`, and resolves when the page
sends it, before any response arrives. The glob grammar is the one of `WaitForResponseAsync`.
The timeout bounds the match, and defaults to the action timeout; zero waits for the test timeout.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `pattern` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `timeout` | [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;WebRequest&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Browser_WaitForRequestAsync_System_Text_RegularExpressions_Regex_System_Nullable_System_TimeSpan__System_Threading_CancellationToken_"></a>

### WaitForRequestAsync(Regex, TimeSpan?, CancellationToken)


```csharp
public Task<WebRequest> WaitForRequestAsync(Regex pattern, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
```


Waits for a request whose URL matches `pattern`. See `WaitForRequestAsync`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `pattern` | [Regex](https://learn.microsoft.com/dotnet/api/system.text.regularexpressions.regex) |  |
| `timeout` | [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;WebRequest&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Browser_WaitForResponseAsync_"></a>
<a id="E2E_Browser_WaitForResponseAsync_E2E_RouteMatcher_System_Nullable_System_TimeSpan__System_Threading_CancellationToken_"></a>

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

<a id="E2E_Browser_WaitForResponseAsync_System_Func_E2E_PageResponse_System_Boolean__System_Nullable_System_TimeSpan__System_Threading_CancellationToken_"></a>

### `WaitForResponseAsync(Func<PageResponse, bool>, TimeSpan?, CancellationToken)`


```csharp
public Task<PageResponse> WaitForResponseAsync(Func<PageResponse, bool> predicate, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
```


Waits for a response on the active tab that `predicate` accepts. The predicate runs per response until one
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

<a id="E2E_Browser_WaitForResponseAsync_System_Func_E2E_PageResponse_System_Threading_Tasks_Task_System_Boolean___System_Nullable_System_TimeSpan__System_Threading_CancellationToken_"></a>

### `WaitForResponseAsync(Func<PageResponse, Task<bool>>, TimeSpan?, CancellationToken)`


```csharp
public Task<PageResponse> WaitForResponseAsync(Func<PageResponse, Task<bool>> predicate, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
```


Waits for a response that an asynchronous `predicate` accepts. See `WaitForResponseAsync`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `predicate` | [Func&lt;PageResponse, Task&lt;bool&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-2) |  |
| `timeout` | [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;PageResponse&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Browser_WaitForResponseAsync_System_String_System_Nullable_System_TimeSpan__System_Threading_CancellationToken_"></a>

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

<a id="E2E_Browser_WaitForResponseAsync_System_Text_RegularExpressions_Regex_System_Nullable_System_TimeSpan__System_Threading_CancellationToken_"></a>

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

<a id="E2E_Browser_WaitForURLAsync_"></a>
<a id="E2E_Browser_WaitForURLAsync_System_String_System_Nullable_System_TimeSpan__System_Threading_CancellationToken_"></a>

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

<a id="E2E_Browser_WaitForURLAsync_System_Text_RegularExpressions_Regex_System_Nullable_System_TimeSpan__System_Threading_CancellationToken_"></a>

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
