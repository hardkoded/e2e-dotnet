---
title: "Screen"
description: "Semantic queries against the current screen. An action or a single-node assertion fails when the query matches more than one node. Narrow it with Filter(Text..."
editUrl: false
prev: false
next: false
sidebar:
  label: "Screen"
  hidden: true
---

<a id="E2E_Screen"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public class Screen
```


Semantic queries against the current screen. An action or a single-node
assertion fails when the query matches more than one node. Narrow it with
[Filter(TextMatch)](/api/E2E/Locator/#E2E_Locator_Filter_E2E_TextMatch_), [First()](/api/E2E/Locator/#E2E_Locator_First), [Last()](/api/E2E/Locator/#E2E_Locator_Last), or [Nth(int)](/api/E2E/Locator/#E2E_Locator_Nth_System_Int32_).

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Derived:** [FrameScreen](/api/E2E/FrameScreen/), [WindowScreen](/api/E2E/WindowScreen/)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Locator/Screen.cs)

## Properties

<a id="E2E_Screen_Keyboard_"></a>
<a id="E2E_Screen_Keyboard"></a>

### Keyboard


```csharp
public Keyboard Keyboard { get; }
```


Keys sent to this screen, to whatever holds focus on it. Upstream's `screen.keyboard`.

**Value:** [Keyboard](/api/E2E/Keyboard/)

## Methods

<a id="E2E_Screen_BackAsync_"></a>
<a id="E2E_Screen_BackAsync_E2E_ActionOptions_System_Threading_CancellationToken_"></a>

### BackAsync(ActionOptions?, CancellationToken)


```csharp
public Task BackAsync(ActionOptions? options = null, CancellationToken cancellationToken = default)
```


Goes back one entry in the history. Throws `UNSUPPORTED_CAPABILITY` where the engine has no back, as the desktop
does. Upstream's `screen.back(options)`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [ActionOptions](/api/E2E/ActionOptions/) | The options of the call: [Timeout](/api/E2E/ActionOptions/#E2E_ActionOptions_Timeout) bounds the call; upstream's options have no key beyond `timeout`. |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) | Cancels the call. |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Screen_BackAsync_System_Threading_CancellationToken_"></a>

### BackAsync(CancellationToken)


```csharp
public Task BackAsync(CancellationToken cancellationToken = default)
```


Goes back one entry in the history, using the action timeout. Throws `UNSUPPORTED_CAPABILITY` where the engine has
no back, as the desktop does. Upstream's `screen.back`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) | Cancels the call. |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Screen_DebugAsync_"></a>
<a id="E2E_Screen_DebugAsync_E2E_ActionOptions_System_Threading_CancellationToken_"></a>

### DebugAsync(ActionOptions?, CancellationToken)


```csharp
public Task DebugAsync(ActionOptions? options = null, CancellationToken cancellationToken = default)
```


Prints `TreeAsync` to [Out](https://learn.microsoft.com/dotnet/api/system.console.out), which NUnit and xUnit v2 capture into the test's output.
xUnit v3 shows it only when the test assembly has `[assembly: CaptureConsole]`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [ActionOptions](/api/E2E/ActionOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Screen_DoubleTapAtAsync_"></a>
<a id="E2E_Screen_DoubleTapAtAsync_E2E_ScreenPoint_E2E_ActionOptions_System_Threading_CancellationToken_"></a>

### DoubleTapAtAsync(ScreenPoint, ActionOptions?, CancellationToken)


```csharp
public Task DoubleTapAtAsync(ScreenPoint point, ActionOptions? options = null, CancellationToken cancellationToken = default)
```


Double-taps a viewport point, in CSS pixels or the device's points, with no node behind it. The engine has to declare the
`doubleTap` pointer action; the web engine sends a primary-button double click. On a device, this sends two presses
at the point, as `DoubleTapAsync` does on a node; their timing on iOS is in the mobile guide's known device limitations. On iOS
it refuses a point the soft keyboard covers or may cover, as `TapAtAsync` does. Upstream's `screen.doubleTapAt`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `point` | [ScreenPoint](/api/E2E/ScreenPoint/) |  |
| `options` | [ActionOptions](/api/E2E/ActionOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

**Exceptions**

| Type | Condition |
| --- | --- |
| [TestException](/api/E2E/TestException/) | `INVALID_ARGUMENT` for a point that is not finite or is negative. |

<a id="E2E_Screen_GetByDisplayValue_"></a>
<a id="E2E_Screen_GetByDisplayValue_E2E_TextMatch_E2E_TextMatchOptions_"></a>

### GetByDisplayValue(TextMatch, TextMatchOptions)


```csharp
public Locator GetByDisplayValue(TextMatch value, TextMatchOptions options)
```


Creates a lazy displayed-value query: the current value of an input, text area, or select. A checkbox or radio never shows its value, so it never matches.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `value` | [TextMatch](/api/E2E/TextMatch/) |  |
| `options` | [TextMatchOptions](/api/E2E/TextMatchOptions/) |  |

**Returns:** [Locator](/api/E2E/Locator/)

<a id="E2E_Screen_GetByDisplayValue_E2E_TextMatch_System_Boolean_"></a>

### GetByDisplayValue(TextMatch, bool)


```csharp
public Locator GetByDisplayValue(TextMatch value, bool exact = true)
```


Creates a lazy displayed-value query: the current value of an input, text area, or select. A checkbox or radio never shows its value, so it never matches.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `value` | [TextMatch](/api/E2E/TextMatch/) |  |
| `exact` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) |  |

**Returns:** [Locator](/api/E2E/Locator/)

<a id="E2E_Screen_GetByLabel_"></a>
<a id="E2E_Screen_GetByLabel_E2E_TextMatch_E2E_TextMatchOptions_"></a>

### GetByLabel(TextMatch, TextMatchOptions)


```csharp
public Locator GetByLabel(TextMatch label, TextMatchOptions options)
```


Creates a lazy accessible-label query: any node whose accessible name matches. On a web page, a node whose `aria-label`, `aria-labelledby` target, or `<label>` text matches.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `label` | [TextMatch](/api/E2E/TextMatch/) |  |
| `options` | [TextMatchOptions](/api/E2E/TextMatchOptions/) |  |

**Returns:** [Locator](/api/E2E/Locator/)

<a id="E2E_Screen_GetByLabel_E2E_TextMatch_System_Boolean_"></a>

### GetByLabel(TextMatch, bool)


```csharp
public Locator GetByLabel(TextMatch label, bool exact = true)
```


Creates a lazy accessible-label query: any node whose accessible name matches. On a web page, a node whose `aria-label`, `aria-labelledby` target, or `<label>` text matches.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `label` | [TextMatch](/api/E2E/TextMatch/) |  |
| `exact` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) |  |

**Returns:** [Locator](/api/E2E/Locator/)

<a id="E2E_Screen_GetByPlaceholder_"></a>
<a id="E2E_Screen_GetByPlaceholder_E2E_TextMatch_E2E_TextMatchOptions_"></a>

### GetByPlaceholder(TextMatch, TextMatchOptions)


```csharp
public Locator GetByPlaceholder(TextMatch placeholder, TextMatchOptions options)
```


Creates a lazy placeholder query.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `placeholder` | [TextMatch](/api/E2E/TextMatch/) |  |
| `options` | [TextMatchOptions](/api/E2E/TextMatchOptions/) |  |

**Returns:** [Locator](/api/E2E/Locator/)

See `GetByPlaceholder` for how the web engine compares the attribute.

<a id="E2E_Screen_GetByPlaceholder_E2E_TextMatch_System_Boolean_"></a>

### GetByPlaceholder(TextMatch, bool)


```csharp
public Locator GetByPlaceholder(TextMatch placeholder, bool exact = true)
```


Creates a lazy placeholder query.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `placeholder` | [TextMatch](/api/E2E/TextMatch/) |  |
| `exact` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) |  |

**Returns:** [Locator](/api/E2E/Locator/)

On the web engine, a [Regex](https://learn.microsoft.com/dotnet/api/system.text.regularexpressions.regex) tests the raw `placeholder` attribute rather than its
whitespace-normalized text, and `exact: false` folds case with Unicode rules rather than `ToLowerInvariant`.

<a id="E2E_Screen_GetByRole_"></a>
<a id="E2E_Screen_GetByRole_System_String_E2E_RoleOptions_"></a>

### GetByRole(string, RoleOptions)


```csharp
public Locator GetByRole(string role, RoleOptions options)
```


Creates a lazy role query narrowed by name, states, or heading level.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `role` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `options` | [RoleOptions](/api/E2E/RoleOptions/) |  |

**Returns:** [Locator](/api/E2E/Locator/)

<a id="E2E_Screen_GetByRole_System_String_E2E_TextMatch_E2E_RoleOptions_"></a>

### GetByRole(string, TextMatch, RoleOptions)


```csharp
public Locator GetByRole(string role, TextMatch name, RoleOptions options)
```


Creates a lazy role query narrowed to an accessible name and the given options.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `role` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `name` | [TextMatch](/api/E2E/TextMatch/) |  |
| `options` | [RoleOptions](/api/E2E/RoleOptions/) |  |

**Returns:** [Locator](/api/E2E/Locator/)

<a id="E2E_Screen_GetByRole_System_String_E2E_TextMatch_System_Boolean_"></a>

### GetByRole(string, TextMatch?, bool)


```csharp
public Locator GetByRole(string role, TextMatch? name = null, bool exact = true)
```


Creates a lazy role query. `img` is read as `image`. A role query never matches a hidden node.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `role` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `name` | [TextMatch](/api/E2E/TextMatch/) |  |
| `exact` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) |  |

**Returns:** [Locator](/api/E2E/Locator/)

A role query never matches a node hidden from the accessibility tree: one that does not render, or one under `aria-hidden`.
On the web, inert content, such as the page behind a modal `<dialog>`, still matches, as in Playwright, though
`TreeAsync` leaves it out (see Inert content in the web reference). On the other query kinds,
[Visible](/api/E2E/TextMatchOptions/#E2E_TextMatchOptions_Visible) keeps only nodes that render, the same check `ToBeVisibleAsync()` makes, so an
`aria-hidden` node that still paints counts as visible. On a device or a desktop app a role query skips every node the engine
marks hidden, which can include one scrolled out of view.

<a id="E2E_Screen_GetByTestId_"></a>
<a id="E2E_Screen_GetByTestId_E2E_TextMatch_"></a>

### GetByTestId(TextMatch)


```csharp
public Locator GetByTestId(TextMatch testId)
```


Creates a lazy test-id query. A string matches the whole id, case-sensitive.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `testId` | [TextMatch](/api/E2E/TextMatch/) |  |

**Returns:** [Locator](/api/E2E/Locator/)

<a id="E2E_Screen_GetByTestId_E2E_TextMatch_E2E_TextMatchOptions_"></a>

### GetByTestId(TextMatch, TextMatchOptions)


```csharp
public Locator GetByTestId(TextMatch testId, TextMatchOptions options)
```


Creates a lazy test-id query. A string matches the whole id, case-sensitive; [Exact](/api/E2E/TextMatchOptions/#E2E_TextMatchOptions_Exact) is ignored.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `testId` | [TextMatch](/api/E2E/TextMatch/) |  |
| `options` | [TextMatchOptions](/api/E2E/TextMatchOptions/) |  |

**Returns:** [Locator](/api/E2E/Locator/)

<a id="E2E_Screen_GetByText_"></a>
<a id="E2E_Screen_GetByText_E2E_TextMatch_E2E_TextMatchOptions_"></a>

### GetByText(TextMatch, TextMatchOptions)


```csharp
public Locator GetByText(TextMatch text, TextMatchOptions options)
```


Creates a lazy visible-text query. It answers with the innermost match, such as a
`<strong>` inside a paragraph. The text of a label answers with the label, not the control it names.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `text` | [TextMatch](/api/E2E/TextMatch/) |  |
| `options` | [TextMatchOptions](/api/E2E/TextMatchOptions/) |  |

**Returns:** [Locator](/api/E2E/Locator/)

<a id="E2E_Screen_GetByText_E2E_TextMatch_System_Boolean_"></a>

### GetByText(TextMatch, bool)


```csharp
public Locator GetByText(TextMatch text, bool exact = true)
```


Creates a lazy visible-text query. It answers with the innermost match, such as a
`<strong>` inside a paragraph. The text of a label answers with the label, not the control it names.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `text` | [TextMatch](/api/E2E/TextMatch/) |  |
| `exact` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) |  |

**Returns:** [Locator](/api/E2E/Locator/)

<a id="E2E_Screen_Members_"></a>
<a id="E2E_Screen_Members__1"></a>

### `Members<T>()`


```csharp
public T Members<T>() where T : class
```


What the engine adds to this screen ([Screen](/api/E2E.Engine/EngineMembersSpec/#E2E_Engine_EngineMembersSpec_Screen) or [Screen](/api/E2E.Engine/EngineExtension/#E2E_Engine_EngineExtension_Screen)) as `T`,
the type it declares: the mobile engine's `viewport` and `locator`, the web and Electron engines' `url`, `locator`, and `evaluate`.
Built on first read and kept. Throws `UNSUPPORTED_CAPABILITY` when the engine adds none. Upstream's `addMembers` copies them onto the
screen; a C# object takes no members at run time.

**Type parameters**

| Name | Description |
| --- | --- |
| `T` |  |

**Returns:** `T`

<a id="E2E_Screen_NavigateAsync_"></a>
<a id="E2E_Screen_NavigateAsync_System_String_E2E_ActionOptions_System_Threading_CancellationToken_"></a>

### NavigateAsync(string, ActionOptions?, CancellationToken)


```csharp
public Task NavigateAsync(string url, ActionOptions? options, CancellationToken cancellationToken = default)
```


`NavigateAsync` with `options`: [Timeout](/api/E2E/ActionOptions/#E2E_ActionOptions_Timeout) bounds the
call, and any member of an engine's own options type (such as the mobile engine's `app`) goes to the engine, which refuses
one it does not take with `INVALID_ARGUMENT`. Upstream's `screen.navigate(url, options)`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `url` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The path or URL to open. |
| `options` | [ActionOptions](/api/E2E/ActionOptions/) | The options of the call, or null. |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) | Cancels the navigation. |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Screen_NavigateAsync_System_String_System_Threading_CancellationToken_"></a>

### NavigateAsync(string, CancellationToken)


```csharp
public Task NavigateAsync(string url, CancellationToken cancellationToken = default)
```


Opens `url` as written on this screen: the engine's navigate resolves it against the app it drives and enforces its scheme
policy. After `App.CloseAsync` on the web it opens a fresh tab. Throws `APP_URL_REQUIRED` for a relative URL when the test declares no
base URL, `POLICY_DENIED` for a malformed URL or a scheme other than `http:` or `https:` (the exact `about:blank` is
admitted; when the app is a file, a `file:` URL for a file in the app file's directory or below it is admitted too), `APP_UNREACHABLE` when nothing answers there, and `ACTION_FAILED` when the response is `204 No Content` or starts a download. Throws `UNSUPPORTED_CAPABILITY` on an engine that opens no URL or link
(Electron, desktop, or a device target with no `app.linkBase`): it launches the app and takes no path. Upstream's `screen.navigate`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `url` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The path or URL to open. |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) | Cancels the navigation. |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Screen_PauseAsync_"></a>
<a id="E2E_Screen_PauseAsync_System_Threading_CancellationToken_"></a>

### PauseAsync(CancellationToken)


```csharp
public Task PauseAsync(CancellationToken cancellationToken = default)
```


Pauses at this line, with the app open, until it is resumed. Without a hold (a program, an MCP session), it returns right
away. Paused time doesn't count toward the test's timeout. Call it with `await` between steps in fixture setup, a
`BeforeEach` hook, or the test body. Upstream's `screen.pause`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Screen_ScreenshotAsync_"></a>
<a id="E2E_Screen_ScreenshotAsync_E2E_AppScreenshotOptions_System_Threading_CancellationToken_"></a>

### ScreenshotAsync(AppScreenshotOptions, CancellationToken)


```csharp
public Task<string> ScreenshotAsync(AppScreenshotOptions options, CancellationToken cancellationToken = default)
```


Captures a redacted evidence screenshot: secure fields are masked at the source. The file is an attempt artifact under
`screenshots/`, and the returned path is absolute (upstream's `screen.screenshot`). A screenshot taken while the page navigates
captures the document showing. Throws `UNSUPPORTED_CAPABILITY` on an engine that keeps no screenshots, and `POLICY_DENIED` on iOS
and Android when a secure field on screen has no bounds to mask.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [AppScreenshotOptions](/api/E2E/AppScreenshotOptions/) | The part of the screen to keep: the whole page with [FullPage](/api/E2E/AppScreenshotOptions/#E2E_AppScreenshotOptions_FullPage), or the rectangle [Clip](/api/E2E/AppScreenshotOptions/#E2E_AppScreenshotOptions_Clip) names. |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) | Cancels the capture. |

**Returns:** [Task&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Screen_ScreenshotAsync_System_String_E2E_AppScreenshotOptions_System_Threading_CancellationToken_"></a>

### ScreenshotAsync(string?, AppScreenshotOptions?, CancellationToken)


```csharp
public Task<string> ScreenshotAsync(string? label = null, AppScreenshotOptions? options = null, CancellationToken cancellationToken = default)
```


Captures a redacted evidence screenshot: secure fields are masked at the source. The file is an attempt artifact under
`screenshots/`, and the returned path is absolute (upstream's `screen.screenshot`). A screenshot taken while the page navigates
captures the document showing. Throws `UNSUPPORTED_CAPABILITY` on an engine that keeps no screenshots, and `POLICY_DENIED` on iOS
and Android when a secure field on screen has no bounds to mask.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `label` | [string](https://learn.microsoft.com/dotnet/api/system.string) | Names the step and joins the file name. |
| `options` | [AppScreenshotOptions](/api/E2E/AppScreenshotOptions/) | The part of the screen to keep: the whole page with [FullPage](/api/E2E/AppScreenshotOptions/#E2E_AppScreenshotOptions_FullPage), or the rectangle [Clip](/api/E2E/AppScreenshotOptions/#E2E_AppScreenshotOptions_Clip) names. |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) | Cancels the capture. |

**Returns:** [Task&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Screen_ScreenshotAsync_System_String_System_Threading_CancellationToken_"></a>

### ScreenshotAsync(string?, CancellationToken)


```csharp
public Task<string> ScreenshotAsync(string? label, CancellationToken cancellationToken)
```


Captures a redacted evidence screenshot of the viewport, as `ScreenshotAsync` does.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `label` | [string](https://learn.microsoft.com/dotnet/api/system.string) | Names the step and joins the file name. |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) | Cancels the capture. |

**Returns:** [Task&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Screen_ScrollToAsync_"></a>
<a id="E2E_Screen_ScrollToAsync_E2E_Engine_ScrollEdge_E2E_ActionOptions_System_Threading_CancellationToken_"></a>

### ScrollToAsync(ScrollEdge, ActionOptions?, CancellationToken)


```csharp
public Task ScrollToAsync(ScrollEdge edge, ActionOptions? options = null, CancellationToken cancellationToken = default)
```


Scrolls a container to an edge, as far as it goes: on the screen the screen's main scrolling content, else the content under its center; on
a locator the node, or its nearest ancestor that scrolls along that axis (on a device, whatever scrolls under a drag inside the node's box,
so locate the list, not a row). Resolves at once when it is there already or nothing scrolls. [Timeout](/api/E2E/ActionOptions/#E2E_ActionOptions_Timeout) bounds the
whole scroll. Upstream's `screen.scrollTo(edge)`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `edge` | [ScrollEdge](/api/E2E.Engine/ScrollEdge/) |  |
| `options` | [ActionOptions](/api/E2E/ActionOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

**Exceptions**

| Type | Condition |
| --- | --- |
| [TestException](/api/E2E/TestException/) | `INVALID_ARGUMENT` for an edge that is not one of the four, and on a frame's screen, whose root is the screen around the frame. |

<a id="E2E_Screen_ScrollUntilVisibleAsync_"></a>
<a id="E2E_Screen_ScrollUntilVisibleAsync_E2E_Locator_E2E_ScrollUntilVisibleOptions_System_Threading_CancellationToken_"></a>

### ScrollUntilVisibleAsync(Locator, ScrollUntilVisibleOptions?, CancellationToken)


```csharp
public Task ScrollUntilVisibleAsync(Locator target, ScrollUntilVisibleOptions? options = null, CancellationToken cancellationToken = default)
```


Scrolls until `target` is visible: polls the target and swipes between polls, scrolling the container under the
screen's center when this is a screen, else the node the scope resolves to. Once found, the engine brings the node into view when it
supports `scrollIntoView`. Every swipe is bounded by the scroll's own deadline, not the action timeout. Upstream's
`screen.scrollUntilVisible`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `target` | [Locator](/api/E2E/Locator/) |  |
| `options` | [ScrollUntilVisibleOptions](/api/E2E/ScrollUntilVisibleOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

**Exceptions**

| Type | Condition |
| --- | --- |
| [TestException](/api/E2E/TestException/) | `LOCATOR_NOT_FOUND` when the target did not become visible in time; `INVALID_LOCATOR` when it belongs to another screen or attempt. |

<a id="E2E_Screen_StartRecordingAsync_"></a>
<a id="E2E_Screen_StartRecordingAsync_E2E_RecordingOptions_System_Threading_CancellationToken_"></a>

### StartRecordingAsync(RecordingOptions?, CancellationToken)


```csharp
public Task StartRecordingAsync(RecordingOptions? options = null, CancellationToken cancellationToken = default)
```


Starts recording the screen, until [StopRecordingAsync(CancellationToken)](#E2E_Screen_StopRecordingAsync_System_Threading_CancellationToken_). One recording at a time, and none while the test's
`video` records, since the engine has one recorder: set the test's video to `off`. A recording still running when the
test ends is stopped and kept. Like the test's video, a recording masks nothing. Upstream's `screen.startRecording`.
Throws `UNSUPPORTED_CAPABILITY` while the test's video records or when the engine records no video, and
`INVALID_ARGUMENT` when another recording is running or its stop is still finishing.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [RecordingOptions](/api/E2E/RecordingOptions/) | Names the file: `recordings/001-<name>.<ext>`. |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) | Cancels the start. |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Screen_StopRecordingAsync_"></a>
<a id="E2E_Screen_StopRecordingAsync_System_Threading_CancellationToken_"></a>

### StopRecordingAsync(CancellationToken)


```csharp
public Task<IReadOnlyList<RecordedVideo>> StopRecordingAsync(CancellationToken cancellationToken = default)
```


Stops the recording and returns its videos, in play order: a file (absolute `Path`) under the attempt's `recordings/`,
named `001-<name>.<ext>`, or a link when a hosted browser or device keeps the recording. There is one video, except on
the web when the page was replaced while it recorded: then one per page. The step links each video in the trace. Never empty.
Upstream's `screen.stopRecording`. Throws `INVALID_ARGUMENT` when no recording is running and `ACTION_FAILED` when nothing
was shown while recording.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) | Cancels the stop. |

**Returns:** [Task&lt;IReadOnlyList&lt;RecordedVideo&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Screen_SwipeAsync_"></a>
<a id="E2E_Screen_SwipeAsync_E2E_SwipeOptions_System_Threading_CancellationToken_"></a>

### SwipeAsync(SwipeOptions, CancellationToken)


```csharp
public Task SwipeAsync(SwipeOptions options, CancellationToken cancellationToken = default)
```


Scrolls the viewport in a direction, [Distance](/api/E2E/SwipeOptions/#E2E_SwipeOptions_Distance) and [Duration](/api/E2E/SwipeOptions/#E2E_SwipeOptions_Duration) deciding how far and
how fast. Upstream's `screen.swipe({ direction })`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [SwipeOptions](/api/E2E/SwipeOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

**Exceptions**

| Type | Condition |
| --- | --- |
| [TestException](/api/E2E/TestException/) | `INVALID_ARGUMENT` when [Timeout](/api/E2E/ActionOptions/#E2E_ActionOptions_Timeout) is set: a viewport swipe has none, as upstream's options have no `timeout` key. |

<a id="E2E_Screen_SwipeAsync_E2E_SwipePathOptions_System_Threading_CancellationToken_"></a>

### SwipeAsync(SwipePathOptions, CancellationToken)


```csharp
public Task SwipeAsync(SwipePathOptions options, CancellationToken cancellationToken = default)
```


Swipes along a path between two viewport points: a touch swipe on a device, a pointer drag on a document platform. The engine has
to declare the `swipeTo` pointer action. Upstream's `screen.swipe({ from, to })`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [SwipePathOptions](/api/E2E/SwipePathOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

**Exceptions**

| Type | Condition |
| --- | --- |
| [TestException](/api/E2E/TestException/) | `INVALID_ARGUMENT` for a point that is not finite or is negative, or a duration that is not a whole number of milliseconds from 16 through 10000. |

<a id="E2E_Screen_TapAtAsync_"></a>
<a id="E2E_Screen_TapAtAsync_E2E_ScreenPoint_E2E_ActionOptions_System_Threading_CancellationToken_"></a>

### TapAtAsync(ScreenPoint, ActionOptions?, CancellationToken)


```csharp
public Task TapAtAsync(ScreenPoint point, ActionOptions? options = null, CancellationToken cancellationToken = default)
```


Taps a viewport point, in CSS pixels or the device's points, with no node behind it. The engine has to declare the `tap` pointer
action. On iOS it fails with `ACTION_FAILED` when the soft keyboard covers the point, is moving, or cannot be ruled out,
and nothing is sent. Upstream's `screen.tapAt`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `point` | [ScreenPoint](/api/E2E/ScreenPoint/) |  |
| `options` | [ActionOptions](/api/E2E/ActionOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

**Exceptions**

| Type | Condition |
| --- | --- |
| [TestException](/api/E2E/TestException/) | `INVALID_ARGUMENT` for a point that is not finite or is negative. |

<a id="E2E_Screen_TreeAsync_"></a>
<a id="E2E_Screen_TreeAsync_E2E_ActionOptions_System_Threading_CancellationToken_"></a>

### TreeAsync(ActionOptions?, CancellationToken)


```csharp
public Task<string> TreeAsync(ActionOptions? options = null, CancellationToken cancellationToken = default)
```


Reads the whole screen once, without waiting, as the agent reads it: one node per line, `#id role "name" text="…" [states]`,
children indented, secrets redacted. The text has the format and size limit of the trace's screen at failure. A node the page does
not show is left out. Use it to write a locator. Takes [Timeout](/api/E2E/ActionOptions/#E2E_ActionOptions_Timeout), the configured action timeout by default.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [ActionOptions](/api/E2E/ActionOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)
