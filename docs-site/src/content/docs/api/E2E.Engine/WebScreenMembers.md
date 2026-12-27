---
title: "WebScreenMembers"
description: "What each screen of a web target adds to PageMembers: WaitForURLAsync, the tab's history, ReloadAsync and ForwardAsync, its Mouse, and the engine's own queri..."
editUrl: false
prev: false
next: false
sidebar:
  label: "WebScreenMembers"
  hidden: true
---

<a id="E2E_Engine_WebScreenMembers"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public sealed class WebScreenMembers : PageMembers
```


What each `screen` of a web target adds to [PageMembers](/api/E2E.Engine/PageMembers/): `WaitForURLAsync`,
the tab's history, `ReloadAsync` and `ForwardAsync`,
its [Mouse](#E2E_Engine_WebScreenMembers_Mouse), and the engine's own queries on it, `Locator` and [FrameLocator(string)](#E2E_Engine_WebScreenMembers_FrameLocator_System_String_). Read as `screen.Members<WebScreenMembers>()`.
Upstream's `WebScreenMembers` (`fixtures.ts`), whose `screenMembers` (`page-members.ts`) builds them.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [PageMembers](/api/E2E.Engine/PageMembers/)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/PageMembers.cs)

## Properties

<a id="E2E_Engine_WebScreenMembers_Mouse_"></a>
<a id="E2E_Engine_WebScreenMembers_Mouse"></a>

### Mouse


```csharp
public WebMouse Mouse { get; }
```


Direct pointer input on this tab, independent of agent observations, whether or not it is the active one. Upstream's `screen.mouse`.

**Value:** [WebMouse](/api/E2E.Engine/WebMouse/)

<a id="E2E_Engine_WebScreenMembers_WebMcp_"></a>
<a id="E2E_Engine_WebScreenMembers_WebMcp"></a>

### WebMcp


```csharp
public WebMcp WebMcp { get; }
```


The tools this tab's page registers through WebMCP, listed and called from test code, even when the tab is in the background. Needs a browser with WebMCP: [WebMcp](/api/E2E.Engine/WebEngineOptions/#E2E_Engine_WebEngineOptions_WebMcp). Upstream's `webMcp`.

**Value:** [WebMcp](/api/E2E.Engine/WebMcp/)

## Methods

<a id="E2E_Engine_WebScreenMembers_ForwardAsync_"></a>
<a id="E2E_Engine_WebScreenMembers_ForwardAsync_E2E_ActionOptions_System_Threading_CancellationToken_"></a>

### ForwardAsync(ActionOptions?, CancellationToken)


```csharp
public Task ForwardAsync(ActionOptions? options = null, CancellationToken cancellationToken = default)
```


Navigates this tab's history forward once. The default timeout is the navigation timeout. A tab with no page to go forward to fails.
Upstream's `screen.forward`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [ActionOptions](/api/E2E/ActionOptions/) | The options of the call: [Timeout](/api/E2E/ActionOptions/#E2E_ActionOptions_Timeout) bounds it. |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) | Cancels the call. |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Engine_WebScreenMembers_ForwardAsync_System_Threading_CancellationToken_"></a>

### ForwardAsync(CancellationToken)


```csharp
public Task ForwardAsync(CancellationToken cancellationToken = default)
```


Navigates this tab's history forward once. The default timeout is the navigation timeout. A tab with no page to go forward to fails.
Upstream's `screen.forward`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) | Cancels the call. |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Engine_WebScreenMembers_FrameLocator_"></a>
<a id="E2E_Engine_WebScreenMembers_FrameLocator_System_String_"></a>

### FrameLocator(string)


```csharp
public FrameScreen FrameLocator(string selector)
```


A screen query scope inside the iframe `selector` names, on this screen's tab. Upstream's `frameLocator`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `selector` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [FrameScreen](/api/E2E/FrameScreen/)

**Exceptions**

| Type | Condition |
| --- | --- |
| [TestException](/api/E2E/TestException/) | `INVALID_LOCATOR`: `selector` is empty. |

<a id="E2E_Engine_WebScreenMembers_Locator_"></a>
<a id="E2E_Engine_WebScreenMembers_Locator_System_String_E2E_BrowserLocatorOptions_"></a>

### Locator(string, BrowserLocatorOptions?)


```csharp
public Locator Locator(string selector, BrowserLocatorOptions? options = null)
```


A locator for a CSS or XPath selector in this screen's tab, for a control no role, label, text, or test id names. With
[Within](/api/E2E/BrowserLocatorOptions/#E2E_BrowserLocatorOptions_Within) the selector runs from each element that locator matches. Upstream's `locator(selector, { within })`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `selector` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `options` | [BrowserLocatorOptions](/api/E2E/BrowserLocatorOptions/) |  |

**Returns:** [Locator](/api/E2E/Locator/)

**Exceptions**

| Type | Condition |
| --- | --- |
| [TestException](/api/E2E/TestException/) | `INVALID_LOCATOR`: `selector` is empty, or [Within](/api/E2E/BrowserLocatorOptions/#E2E_BrowserLocatorOptions_Within) belongs to another screen. |

<a id="E2E_Engine_WebScreenMembers_ReloadAsync_"></a>
<a id="E2E_Engine_WebScreenMembers_ReloadAsync_E2E_ActionOptions_System_Threading_CancellationToken_"></a>

### ReloadAsync(ActionOptions?, CancellationToken)


```csharp
public Task ReloadAsync(ActionOptions? options = null, CancellationToken cancellationToken = default)
```


Reloads this tab's document and waits for its `load` event. The default timeout is the navigation timeout. Upstream's `screen.reload`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [ActionOptions](/api/E2E/ActionOptions/) | The options of the call: [Timeout](/api/E2E/ActionOptions/#E2E_ActionOptions_Timeout) bounds it. |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) | Cancels the call. |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Engine_WebScreenMembers_ReloadAsync_System_Threading_CancellationToken_"></a>

### ReloadAsync(CancellationToken)


```csharp
public Task ReloadAsync(CancellationToken cancellationToken = default)
```


Reloads this tab's document and waits for its `load` event. The default timeout is the navigation timeout. Upstream's `screen.reload`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) | Cancels the call. |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Engine_WebScreenMembers_WaitForURLAsync_"></a>
<a id="E2E_Engine_WebScreenMembers_WaitForURLAsync_System_String_System_Nullable_System_TimeSpan__System_Threading_CancellationToken_"></a>

### WaitForURLAsync(string, TimeSpan?, CancellationToken)


```csharp
public Task WaitForURLAsync(string url, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
```


Waits until this screen's tab URL matches `url`, read as a URL glob: `*` matches within one path segment,
`**` crosses `/`, `{a,b}` matches either, `\` escapes the next character, and `?` is a literal. A relative
glob resolves against the base URL, a string with no wildcard matches the one URL it resolves to, and the empty string matches any
URL. The default timeout is the test timeout, or the action timeout in a session with no deadline; zero waits for the test timeout.
Upstream's `screen.waitForURL`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `url` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The path or URL glob to wait for. |
| `timeout` | [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan) | The wait's own timeout, or null for the test timeout. |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) | Cancels the wait. |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

**Exceptions**

| Type | Condition |
| --- | --- |
| [TestException](/api/E2E/TestException/) | `APP_NOT_OPEN`: no app page is open. `APP_URL_REQUIRED`: a relative pattern with no app URL. `INVALID_ARGUMENT`: a negative timeout or a malformed URL glob. `ASSERTION_FAILED`: the URL never matched. |

<a id="E2E_Engine_WebScreenMembers_WaitForURLAsync_System_Text_RegularExpressions_Regex_System_Nullable_System_TimeSpan__System_Threading_CancellationToken_"></a>

### WaitForURLAsync(Regex, TimeSpan?, CancellationToken)


```csharp
public Task WaitForURLAsync(Regex pattern, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
```


Waits until this screen's tab URL matches `pattern`, tested against the complete URL. See `WaitForURLAsync`. Upstream's `screen.waitForURL`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `pattern` | [Regex](https://learn.microsoft.com/dotnet/api/system.text.regularexpressions.regex) | The pattern to wait for. |
| `timeout` | [TimeSpan?](https://learn.microsoft.com/dotnet/api/system.timespan) | The wait's own timeout, or null for the test timeout. |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) | Cancels the wait. |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)
