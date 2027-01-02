---
title: "Locator"
description: "A query that resolves against a fresh observation every time it is used."
editUrl: false
prev: false
next: false
sidebar:
  label: "Locator"
  hidden: true
---

<a id="E2E_Locator"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed class Locator
```


A query that resolves against a fresh observation every time it is used.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Locator/Screen.cs)

## Methods

<a id="E2E_Locator_AllAsync_"></a>
<a id="E2E_Locator_AllAsync_System_Threading_CancellationToken_"></a>

### AllAsync(CancellationToken)


```csharp
public Task<IReadOnlyList<Locator>> AllAsync(CancellationToken cancellationToken = default)
```


One [Nth(int)](#E2E_Locator_Nth_System_Int32_) locator per current match, without waiting. Empty when nothing matches.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;IReadOnlyList&lt;Locator&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Locator_AllTextContentsAsync_"></a>
<a id="E2E_Locator_AllTextContentsAsync_System_Threading_CancellationToken_"></a>

### AllTextContentsAsync(CancellationToken)


```csharp
public Task<IReadOnlyList<string>> AllTextContentsAsync(CancellationToken cancellationToken = default)
```


Reads the whitespace-normalized rendered text of every current match, without waiting. Empty when nothing matches.
Fails with `POLICY_DENIED` when any match is a secure field.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;IReadOnlyList&lt;string&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

Scope the read to the list or table you are checking: a single read covers the whole list only if all rows are present at once.
Wait for the page to confirm that loading finished, such as `Screen.GetByText("Items loaded").WaitForAsync()`: this method does
not wait, and a single read can miss rows in a paginated or virtualized list. Use list-form `ToHaveTextAsync([...])` when order
matters; for a complete list of exact, normalized strings in any order, compare sorted copies with `ToEqual`,
so every occurrence counts.

<a id="E2E_Locator_BlurAsync_"></a>
<a id="E2E_Locator_BlurAsync_E2E_ActionOptions_System_Threading_CancellationToken_"></a>

### BlurAsync(ActionOptions?, CancellationToken)


```csharp
public Task BlurAsync(ActionOptions? options = null, CancellationToken cancellationToken = default)
```


Removes focus from the matched node if it is focused.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [ActionOptions](/api/E2E/ActionOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Locator_BoundingBoxAsync_"></a>
<a id="E2E_Locator_BoundingBoxAsync_System_Threading_CancellationToken_"></a>

### BoundingBoxAsync(CancellationToken)


```csharp
public Task<BoundingBox?> BoundingBoxAsync(CancellationToken cancellationToken = default)
```


Waits up to the action timeout for one match, then reads its viewport-relative box once, or null when the node lays out no box
(`display: none` on it or an ancestor, or any `display: contents` element) or the engine does not report one. On web, as
in Playwright, the box of a stroked SVG shape includes its stroke, so a horizontal `<line>` with `stroke-width="12"` is 12
pixels tall.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;BoundingBox&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Locator_CheckAsync_"></a>
<a id="E2E_Locator_CheckAsync_E2E_ActionOptions_System_Threading_CancellationToken_"></a>

### CheckAsync(ActionOptions?, CancellationToken)


```csharp
public Task CheckAsync(ActionOptions? options = null, CancellationToken cancellationToken = default)
```


Checks a checkbox, switch, or `role="radio"` with one click. On a device, give a toggle whose label or bounds change with its state
a unique test id so its new state can be confirmed, and `TapAsync()` a toggle that asks for confirmation before it changes. It fails
with `ACTION_FAILED` when the control's checked state did not change after the click or tap before the timeout. A device control that
stood among lookalikes, or that the read after the tap cannot find, passes unconfirmed; only one found still in its old state fails, which
includes a lookalike or a control with its test id that takes its place. On a device, a matched toggle that exposes no checked state fails
with `UNSUPPORTED_CAPABILITY` before the tap, since it would flip blind.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [ActionOptions](/api/E2E/ActionOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Locator_ClearAsync_"></a>
<a id="E2E_Locator_ClearAsync_E2E_ActionOptions_System_Threading_CancellationToken_"></a>

### ClearAsync(ActionOptions?, CancellationToken)


```csharp
public Task ClearAsync(ActionOptions? options = null, CancellationToken cancellationToken = default)
```


Empties a text field. On the web, calling it on a checkbox fails with `ACTION_FAILED`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [ActionOptions](/api/E2E/ActionOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Locator_ClickAsync_"></a>
<a id="E2E_Locator_ClickAsync_E2E_ActionOptions_System_Threading_CancellationToken_"></a>

### ClickAsync(ActionOptions?, CancellationToken)


```csharp
public Task ClickAsync(ActionOptions? options = null, CancellationToken cancellationToken = default)
```


Alias of `TapAsync`, marked with [Mouse](/api/E2E.Engine/TapPointer/#E2E_Engine_TapPointer_Mouse) so an engine that
emulates a touchscreen sends a mouse click for it. Upstream's `click()`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [ActionOptions](/api/E2E/ActionOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Locator_ClickAsync_E2E_ClickOptions_System_Threading_CancellationToken_"></a>

### ClickAsync(ClickOptions?, CancellationToken)


```csharp
public Task ClickAsync(ClickOptions? options, CancellationToken cancellationToken = default)
```


Alias of `TapAsync`, marked with [Mouse](/api/E2E.Engine/TapPointer/#E2E_Engine_TapPointer_Mouse) so an engine that
emulates a touchscreen sends a mouse click for it.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [ClickOptions](/api/E2E/ClickOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Locator_ClickAsync_E2E_TapOptions_System_Threading_CancellationToken_"></a>

### ClickAsync(TapOptions?, CancellationToken)


```csharp
public Task ClickAsync(TapOptions? options, CancellationToken cancellationToken = default)
```


Alias of `TapAsync`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [TapOptions](/api/E2E/TapOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Locator_CountAsync_"></a>
<a id="E2E_Locator_CountAsync_System_Threading_CancellationToken_"></a>

### CountAsync(CancellationToken)


```csharp
public Task<int> CountAsync(CancellationToken cancellationToken = default)
```


Counts current matches without waiting.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;int&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Locator_DblClickAsync_"></a>
<a id="E2E_Locator_DblClickAsync_E2E_ActionOptions_System_Threading_CancellationToken_"></a>

### DblClickAsync(ActionOptions?, CancellationToken)


```csharp
public Task DblClickAsync(ActionOptions? options = null, CancellationToken cancellationToken = default)
```


Alias of `DoubleTapAsync`, marked with [Mouse](/api/E2E.Engine/TapPointer/#E2E_Engine_TapPointer_Mouse) so an engine that
emulates a touchscreen sends a mouse double-click for it. Upstream's `dblclick()`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [ActionOptions](/api/E2E/ActionOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Locator_DblClickAsync_E2E_ClickOptions_System_Threading_CancellationToken_"></a>

### DblClickAsync(ClickOptions?, CancellationToken)


```csharp
public Task DblClickAsync(ClickOptions? options, CancellationToken cancellationToken = default)
```


Alias of `DoubleTapAsync`, marked with [Mouse](/api/E2E.Engine/TapPointer/#E2E_Engine_TapPointer_Mouse) so an engine that
emulates a touchscreen sends a mouse double-click for it.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [ClickOptions](/api/E2E/ClickOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Locator_DoubleTapAsync_"></a>
<a id="E2E_Locator_DoubleTapAsync_E2E_ActionOptions_System_Threading_CancellationToken_"></a>

### DoubleTapAsync(ActionOptions?, CancellationToken)


```csharp
public Task DoubleTapAsync(ActionOptions? options = null, CancellationToken cancellationToken = default)
```


Double taps the node, waiting for exactly one enabled match.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [ActionOptions](/api/E2E/ActionOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Locator_DoubleTapAsync_E2E_ClickOptions_System_Threading_CancellationToken_"></a>

### DoubleTapAsync(ClickOptions?, CancellationToken)


```csharp
public Task DoubleTapAsync(ClickOptions? options, CancellationToken cancellationToken = default)
```


Double taps the node. [Modifiers](/api/E2E/ClickOptions/#E2E_ClickOptions_Modifiers) are held for both taps, as for `TapAsync`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [ClickOptions](/api/E2E/ClickOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Locator_DragToAsync_"></a>
<a id="E2E_Locator_DragToAsync_E2E_Locator_E2E_ActionOptions_System_Threading_CancellationToken_"></a>

### DragToAsync(Locator, ActionOptions?, CancellationToken)


```csharp
public Task DragToAsync(Locator target, ActionOptions? options = null, CancellationToken cancellationToken = default)
```


Drags the node onto `target`. The drop target resolves inside the retry, so a target that changes under the
drag is resolved again along with the source. If the drop target is in the page but hidden until the source is pressed, locate it with
`GetByTestId()` or a web selector: a role query skips hidden elements, so the drag fails with `LOCATOR_NOT_FOUND` before the
press. A target that the press adds to the page can't be found either way.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `target` | [Locator](./) |  |
| `options` | [ActionOptions](/api/E2E/ActionOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

**Exceptions**

| Type | Condition |
| --- | --- |
| [TestException](/api/E2E/TestException/) | `target` is a locator of another screen (`INVALID_LOCATOR`). |

<a id="E2E_Locator_FillAsync_"></a>
<a id="E2E_Locator_FillAsync_E2E_Secret_E2E_ActionOptions_System_Threading_CancellationToken_"></a>

### FillAsync(Secret, ActionOptions?, CancellationToken)


```csharp
public Task FillAsync(Secret value, ActionOptions? options = null, CancellationToken cancellationToken = default)
```


Fills a secret. The engine marks the value sensitive and never reports it. A secret whose value a provider computes is asked
for it inside the step, before the node is looked for, and the value joins redaction before it is filled. A provider that returns less than
six code points fails the step with `AUTH_CREDENTIAL_UNAVAILABLE` (a password) or `SECRET_UNAVAILABLE`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `value` | [Secret](/api/E2E/Secret/) |  |
| `options` | [ActionOptions](/api/E2E/ActionOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Locator_FillAsync_System_String_E2E_ActionOptions_System_Threading_CancellationToken_"></a>

### FillAsync(string, ActionOptions?, CancellationToken)


```csharp
public Task FillAsync(string value, ActionOptions? options = null, CancellationToken cancellationToken = default)
```


Sets the value of a text field. On the web, calling it on a checkbox or entering nonnumeric text in a number input fails with
`ACTION_FAILED`. A null value, such as an unset environment variable, fails with `INVALID_ARGUMENT` before any action.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `value` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `options` | [ActionOptions](/api/E2E/ActionOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Locator_Filter_"></a>
<a id="E2E_Locator_Filter_E2E_Locator_"></a>

### Filter(Locator)


```csharp
public Locator Filter(Locator has)
```


Keeps the matches with a descendant that `has` matches. `has` resolves inside each match.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `has` | [Locator](./) |  |

**Returns:** [Locator](./)

<a id="E2E_Locator_Filter_E2E_TextMatch_"></a>

### Filter(TextMatch)


```csharp
public Locator Filter(TextMatch hasText)
```


Keeps the matches whose own or descendants' name, text, or value contains `hasText`, ignoring case.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `hasText` | [TextMatch](/api/E2E/TextMatch/) |  |

**Returns:** [Locator](./)

<a id="E2E_Locator_Filter_E2E_TextMatch_E2E_TextMatch_E2E_Locator_E2E_Locator_"></a>

### Filter(TextMatch?, TextMatch?, Locator?, Locator?)


```csharp
public Locator Filter(TextMatch? hasText = null, TextMatch? hasNotText = null, Locator? has = null, Locator? hasNot = null)
```


Adds deterministic filters, upstream's `locator.filter({ hasText, hasNotText, has, hasNot })`. Every filter given must hold
for a match. `hasText` and `hasNotText` are case-insensitive substrings of the match's own or descendants' name, text, or
value, or a [Regex](https://learn.microsoft.com/dotnet/api/system.text.regularexpressions.regex) as written. `has` keeps a match whose subtree resolves the inner
locator, and `hasNot` drops it. Both resolve inside each match. .NET-only: the named-argument form of upstream's options
object, beside [Filter(TextMatch)](#E2E_Locator_Filter_E2E_TextMatch_) and [Filter(Locator)](#E2E_Locator_Filter_E2E_Locator_).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `hasText` | [TextMatch](/api/E2E/TextMatch/) |  |
| `hasNotText` | [TextMatch](/api/E2E/TextMatch/) |  |
| `has` | [Locator](./) |  |
| `hasNot` | [Locator](./) |  |

**Returns:** [Locator](./)

**Exceptions**

| Type | Condition |
| --- | --- |
| [TestException](/api/E2E/TestException/) | `INVALID_LOCATOR`: no filter is given, or the `has` or `hasNot` locator belongs to another screen or attempt. |

<a id="E2E_Locator_First_"></a>
<a id="E2E_Locator_First"></a>

### First()


```csharp
public Locator First()
```


**Returns:** [Locator](./)

<a id="E2E_Locator_FocusAsync_"></a>
<a id="E2E_Locator_FocusAsync_E2E_ActionOptions_System_Threading_CancellationToken_"></a>

### FocusAsync(ActionOptions?, CancellationToken)


```csharp
public Task FocusAsync(ActionOptions? options = null, CancellationToken cancellationToken = default)
```


Focuses the node. On the web, a text field, textarea, or contenteditable element that did not have focus gets its caret at the end of
its content. A focus handler on the page that selects the content still applies.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [ActionOptions](/api/E2E/ActionOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Locator_GetAttributeAsync_"></a>
<a id="E2E_Locator_GetAttributeAsync_System_String_System_Threading_CancellationToken_"></a>

### GetAttributeAsync(string, CancellationToken)


```csharp
public Task<string?> GetAttributeAsync(string name, CancellationToken cancellationToken = default)
```


Waits up to the action timeout for one match, then reads one platform attribute once, or null when the node does not have it. The name matches in any letter case, as an HTML attribute name does in a page: `GetAttributeAsync("tabIndex")` reads `tabindex`. A name the document keeps in mixed case, such as an SVG `viewBox`, has to be written that way. Reading `value` fails with `POLICY_DENIED` on a secure field.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `name` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Locator_GetByDisplayValue_"></a>
<a id="E2E_Locator_GetByDisplayValue_E2E_TextMatch_E2E_TextMatchOptions_"></a>

### GetByDisplayValue(TextMatch, TextMatchOptions)


```csharp
public Locator GetByDisplayValue(TextMatch value, TextMatchOptions options)
```


Creates a displayed-value query among this locator's descendants.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `value` | [TextMatch](/api/E2E/TextMatch/) |  |
| `options` | [TextMatchOptions](/api/E2E/TextMatchOptions/) |  |

**Returns:** [Locator](./)

<a id="E2E_Locator_GetByDisplayValue_E2E_TextMatch_System_Boolean_"></a>

### GetByDisplayValue(TextMatch, bool)


```csharp
public Locator GetByDisplayValue(TextMatch value, bool exact = true)
```


Creates a displayed-value query among this locator's descendants.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `value` | [TextMatch](/api/E2E/TextMatch/) |  |
| `exact` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) |  |

**Returns:** [Locator](./)

<a id="E2E_Locator_GetByLabel_"></a>
<a id="E2E_Locator_GetByLabel_E2E_TextMatch_E2E_TextMatchOptions_"></a>

### GetByLabel(TextMatch, TextMatchOptions)


```csharp
public Locator GetByLabel(TextMatch label, TextMatchOptions options)
```


Creates a label query among this locator's descendants.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `label` | [TextMatch](/api/E2E/TextMatch/) |  |
| `options` | [TextMatchOptions](/api/E2E/TextMatchOptions/) |  |

**Returns:** [Locator](./)

<a id="E2E_Locator_GetByLabel_E2E_TextMatch_System_Boolean_"></a>

### GetByLabel(TextMatch, bool)


```csharp
public Locator GetByLabel(TextMatch label, bool exact = true)
```


Creates a label query among this locator's descendants.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `label` | [TextMatch](/api/E2E/TextMatch/) |  |
| `exact` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) |  |

**Returns:** [Locator](./)

<a id="E2E_Locator_GetByPlaceholder_"></a>
<a id="E2E_Locator_GetByPlaceholder_E2E_TextMatch_E2E_TextMatchOptions_"></a>

### GetByPlaceholder(TextMatch, TextMatchOptions)


```csharp
public Locator GetByPlaceholder(TextMatch placeholder, TextMatchOptions options)
```


Creates a placeholder query among this locator's descendants.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `placeholder` | [TextMatch](/api/E2E/TextMatch/) |  |
| `options` | [TextMatchOptions](/api/E2E/TextMatchOptions/) |  |

**Returns:** [Locator](./)

<a id="E2E_Locator_GetByPlaceholder_E2E_TextMatch_System_Boolean_"></a>

### GetByPlaceholder(TextMatch, bool)


```csharp
public Locator GetByPlaceholder(TextMatch placeholder, bool exact = true)
```


Creates a placeholder query among this locator's descendants.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `placeholder` | [TextMatch](/api/E2E/TextMatch/) |  |
| `exact` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) |  |

**Returns:** [Locator](./)

<a id="E2E_Locator_GetByRole_"></a>
<a id="E2E_Locator_GetByRole_System_String_E2E_RoleOptions_"></a>

### GetByRole(string, RoleOptions)


```csharp
public Locator GetByRole(string role, RoleOptions options)
```


Creates a role query among this locator's descendants.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `role` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `options` | [RoleOptions](/api/E2E/RoleOptions/) |  |

**Returns:** [Locator](./)

<a id="E2E_Locator_GetByRole_System_String_E2E_TextMatch_E2E_RoleOptions_"></a>

### GetByRole(string, TextMatch, RoleOptions)


```csharp
public Locator GetByRole(string role, TextMatch name, RoleOptions options)
```


Creates a role query among this locator's descendants.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `role` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `name` | [TextMatch](/api/E2E/TextMatch/) |  |
| `options` | [RoleOptions](/api/E2E/RoleOptions/) |  |

**Returns:** [Locator](./)

<a id="E2E_Locator_GetByRole_System_String_E2E_TextMatch_System_Boolean_"></a>

### GetByRole(string, TextMatch?, bool)


```csharp
public Locator GetByRole(string role, TextMatch? name = null, bool exact = true)
```


Creates a role query among this locator's descendants.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `role` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `name` | [TextMatch](/api/E2E/TextMatch/) |  |
| `exact` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) |  |

**Returns:** [Locator](./)

<a id="E2E_Locator_GetByTestId_"></a>
<a id="E2E_Locator_GetByTestId_E2E_TextMatch_"></a>

### GetByTestId(TextMatch)


```csharp
public Locator GetByTestId(TextMatch testId)
```


Creates a test-id query among this locator's descendants.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `testId` | [TextMatch](/api/E2E/TextMatch/) |  |

**Returns:** [Locator](./)

<a id="E2E_Locator_GetByTestId_E2E_TextMatch_E2E_TextMatchOptions_"></a>

### GetByTestId(TextMatch, TextMatchOptions)


```csharp
public Locator GetByTestId(TextMatch testId, TextMatchOptions options)
```


Creates a test-id query among this locator's descendants.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `testId` | [TextMatch](/api/E2E/TextMatch/) |  |
| `options` | [TextMatchOptions](/api/E2E/TextMatchOptions/) |  |

**Returns:** [Locator](./)

<a id="E2E_Locator_GetByText_"></a>
<a id="E2E_Locator_GetByText_E2E_TextMatch_E2E_TextMatchOptions_"></a>

### GetByText(TextMatch, TextMatchOptions)


```csharp
public Locator GetByText(TextMatch text, TextMatchOptions options)
```


Creates a visible-text query among this locator's descendants.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `text` | [TextMatch](/api/E2E/TextMatch/) |  |
| `options` | [TextMatchOptions](/api/E2E/TextMatchOptions/) |  |

**Returns:** [Locator](./)

<a id="E2E_Locator_GetByText_E2E_TextMatch_System_Boolean_"></a>

### GetByText(TextMatch, bool)


```csharp
public Locator GetByText(TextMatch text, bool exact = true)
```


Creates a visible-text query among this locator's descendants.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `text` | [TextMatch](/api/E2E/TextMatch/) |  |
| `exact` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) |  |

**Returns:** [Locator](./)

<a id="E2E_Locator_HoverAsync_"></a>
<a id="E2E_Locator_HoverAsync_E2E_ActionOptions_System_Threading_CancellationToken_"></a>

### HoverAsync(ActionOptions?, CancellationToken)


```csharp
public Task HoverAsync(ActionOptions? options = null, CancellationToken cancellationToken = default)
```


Moves the pointer over the node.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [ActionOptions](/api/E2E/ActionOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Locator_InputValueAsync_"></a>
<a id="E2E_Locator_InputValueAsync_System_Threading_CancellationToken_"></a>

### InputValueAsync(CancellationToken)


```csharp
public Task<string> InputValueAsync(CancellationToken cancellationToken = default)
```


Waits up to the action timeout for one match, then reads an input value once, the empty string for a field with none. Does not retry for a value and does not verify an earlier `act`. A checkbox or
radio reads its value attribute, `on` when it has none, whatever its checked state. Fails with
`POLICY_DENIED` on a secure field, and with `ACTION_FAILED` on a node with no value, such as a heading or a button.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Locator_IsCheckedAsync_"></a>
<a id="E2E_Locator_IsCheckedAsync_System_Threading_CancellationToken_"></a>

### IsCheckedAsync(CancellationToken)


```csharp
public Task<bool> IsCheckedAsync(CancellationToken cancellationToken = default)
```


Waits up to the action timeout for one match, then reads its checked state once. A checkable role with no state reported reads false. Fails with `ACTION_FAILED` on a node with no checked state, such as a button or a heading.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;bool&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Locator_IsDisabledAsync_"></a>
<a id="E2E_Locator_IsDisabledAsync_System_Threading_CancellationToken_"></a>

### IsDisabledAsync(CancellationToken)


```csharp
public Task<bool> IsDisabledAsync(CancellationToken cancellationToken = default)
```


Waits up to the action timeout for one match, then reads its disabled state once, the negation of [IsEnabledAsync(CancellationToken)](#E2E_Locator_IsEnabledAsync_System_Threading_CancellationToken_).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;bool&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Locator_IsEnabledAsync_"></a>
<a id="E2E_Locator_IsEnabledAsync_System_Threading_CancellationToken_"></a>

### IsEnabledAsync(CancellationToken)


```csharp
public Task<bool> IsEnabledAsync(CancellationToken cancellationToken = default)
```


Waits up to the action timeout for one match, then reads its enabled state once.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;bool&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Locator_IsHiddenAsync_"></a>
<a id="E2E_Locator_IsHiddenAsync_System_Threading_CancellationToken_"></a>

### IsHiddenAsync(CancellationToken)


```csharp
public Task<bool> IsHiddenAsync(CancellationToken cancellationToken = default)
```


Reads current hidden or absent state, the negation of [IsVisibleAsync(CancellationToken)](#E2E_Locator_IsVisibleAsync_System_Threading_CancellationToken_).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;bool&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Locator_IsVisibleAsync_"></a>
<a id="E2E_Locator_IsVisibleAsync_System_Threading_CancellationToken_"></a>

### IsVisibleAsync(CancellationToken)


```csharp
public Task<bool> IsVisibleAsync(CancellationToken cancellationToken = default)
```


Reads current visibility: true when exactly one visible node matches. More than one match fails.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;bool&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Locator_Last_"></a>
<a id="E2E_Locator_Last"></a>

### Last()


```csharp
public Locator Last()
```


**Returns:** [Locator](./)

<a id="E2E_Locator_LongPressAsync_"></a>
<a id="E2E_Locator_LongPressAsync_E2E_LongPressOptions_System_Threading_CancellationToken_"></a>

### LongPressAsync(LongPressOptions?, CancellationToken)


```csharp
public Task LongPressAsync(LongPressOptions? options = null, CancellationToken cancellationToken = default)
```


Holds a press on the node for [Duration](/api/E2E/LongPressOptions/#E2E_LongPressOptions_Duration), from 100 ms through 10 s; without one the engine holds its default.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [LongPressOptions](/api/E2E/LongPressOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

**Exceptions**

| Type | Condition |
| --- | --- |
| [ArgumentOutOfRangeException](https://learn.microsoft.com/dotnet/api/system.argumentoutofrangeexception) | The duration is not a whole number of milliseconds from 100 through 10000 (upstream's `INVALID_ARGUMENT`). |

<a id="E2E_Locator_Nth_"></a>
<a id="E2E_Locator_Nth_System_Int32_"></a>

### Nth(int)


```csharp
public Locator Nth(int index)
```


**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `index` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |

**Returns:** [Locator](./)

<a id="E2E_Locator_Or_"></a>
<a id="E2E_Locator_Or_E2E_Locator_"></a>

### Or(Locator)


```csharp
public Locator Or(Locator other)
```


Matches either locator, preserving document order without duplicate nodes. `a.Or(b)` stays strict: when both match
different nodes, an action fails with `LOCATOR_AMBIGUOUS`, so add [First()](#E2E_Locator_First) if either will do. Both locators must come
from the same screen and attempt. Upstream's `locator.or`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `other` | [Locator](./) |  |

**Returns:** [Locator](./)

**Exceptions**

| Type | Condition |
| --- | --- |
| [TestException](/api/E2E/TestException/) | `INVALID_LOCATOR`: `other` belongs to another screen or attempt. |

<a id="E2E_Locator_PressAsync_"></a>
<a id="E2E_Locator_PressAsync_System_String_E2E_ActionOptions_System_Threading_CancellationToken_"></a>

### PressAsync(string, ActionOptions?, CancellationToken)


```csharp
public Task PressAsync(string key, ActionOptions? options = null, CancellationToken cancellationToken = default)
```


Presses a key on the node: zero or more modifiers and one key, joined with `+`, as [KeyGrammar](/api/E2E.Engine/KeyGrammar/) lists them.
`Shift++` presses `+`. On the web engine, a character that is not on a US keyboard (`é`, `中`) is pressed in
Chromium only. The page gets the same `keydown`, `input`, and `keyup` as for any key, with an empty `code` and a
`keyCode` of 0. In Firefox and WebKit it fails with `UNSUPPORTED_CAPABILITY`; enter it with `FillAsync` or
`PressSequentiallyAsync`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `key` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `options` | [ActionOptions](/api/E2E/ActionOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Locator_PressSequentiallyAsync_"></a>
<a id="E2E_Locator_PressSequentiallyAsync_System_String_E2E_PressSequentiallyOptions_System_Threading_CancellationToken_"></a>

### PressSequentiallyAsync(string, PressSequentiallyOptions?, CancellationToken)


```csharp
public Task PressSequentiallyAsync(string text, PressSequentiallyOptions? options = null, CancellationToken cancellationToken = default)
```


Focuses the input and types `text`, so the app receives key events. Core composes it from the engine's
`focus` action and its keyboard: with no [Delay](/api/E2E/PressSequentiallyOptions/#E2E_PressSequentiallyOptions_Delay) the whole text is one keyboard call, and with one
each code point is its own call, with the delay waited between them. The whole call shares one [Timeout](/api/E2E/ActionOptions/#E2E_ActionOptions_Timeout): a
pause is cut at the deadline, no character is sent past it, and the call fails with `ACTION_FAILED` naming how many it typed. A target
whose engine declares no keyboard, or does not declare `focus`, is refused with `UNSUPPORTED_CAPABILITY` before any node
resolves. A secret is not typed as keystrokes; pass it to `FillAsync`. On the
web, a field that already has focus takes the text at its caret. An `email` or `number` input has no caret position to set,
so the browser decides where the text goes.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `text` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `options` | [PressSequentiallyOptions](/api/E2E/PressSequentiallyOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Locator_ScreenshotAsync_"></a>
<a id="E2E_Locator_ScreenshotAsync_System_String_System_Threading_CancellationToken_"></a>

### ScreenshotAsync(string?, CancellationToken)


```csharp
public Task<string> ScreenshotAsync(string? label = null, CancellationToken cancellationToken = default)
```


Captures the one match as a PNG: the engine's screenshot of the screen, cut to the part of the match's box inside the viewport, at the
screenshot's own pixel density. The match is scrolled into view when the engine can, and a capture taken while it or the viewport moved is
taken again. The file is an attempt artifact under `screenshots/`, and the returned path is absolute. Upstream's `locator.screenshot`.
Fails with `LOCATOR_NOT_FOUND` when the match never has pixels to capture, and `UNSUPPORTED_CAPABILITY` on an engine that keeps no screenshots.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `label` | [string](https://learn.microsoft.com/dotnet/api/system.string) | Names the step and joins the file name. |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) | Cancels the capture. |

**Returns:** [Task&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Locator_ScrollIntoViewAsync_"></a>
<a id="E2E_Locator_ScrollIntoViewAsync_E2E_ActionOptions_System_Threading_CancellationToken_"></a>

### ScrollIntoViewAsync(ActionOptions?, CancellationToken)


```csharp
public Task ScrollIntoViewAsync(ActionOptions? options = null, CancellationToken cancellationToken = default)
```


**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [ActionOptions](/api/E2E/ActionOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Locator_ScrollToAsync_"></a>
<a id="E2E_Locator_ScrollToAsync_E2E_Engine_ScrollEdge_E2E_ActionOptions_System_Threading_CancellationToken_"></a>

### ScrollToAsync(ScrollEdge, ActionOptions?, CancellationToken)


```csharp
public Task ScrollToAsync(ScrollEdge edge, ActionOptions? options = null, CancellationToken cancellationToken = default)
```


Scrolls the node, or its nearest ancestor that scrolls along the edge's axis, to `edge`, as far as it goes. See
`ScrollToAsync`. Upstream's `locator.scrollTo(edge)`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `edge` | [ScrollEdge](/api/E2E.Engine/ScrollEdge/) |  |
| `options` | [ActionOptions](/api/E2E/ActionOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Locator_ScrollUntilVisibleAsync_"></a>
<a id="E2E_Locator_ScrollUntilVisibleAsync_E2E_Locator_E2E_ScrollUntilVisibleOptions_System_Threading_CancellationToken_"></a>

### ScrollUntilVisibleAsync(Locator, ScrollUntilVisibleOptions?, CancellationToken)


```csharp
public Task ScrollUntilVisibleAsync(Locator target, ScrollUntilVisibleOptions? options = null, CancellationToken cancellationToken = default)
```


Scrolls this locator's node until `target` is visible: the node itself swipes, so a scroll container pages
without the pointer having to hover it first. Both locators must come from the same screen. Upstream's `locator.scrollUntilVisible`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `target` | [Locator](./) |  |
| `options` | [ScrollUntilVisibleOptions](/api/E2E/ScrollUntilVisibleOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Locator_SecondaryTapAsync_"></a>
<a id="E2E_Locator_SecondaryTapAsync_E2E_ClickOptions_System_Threading_CancellationToken_"></a>

### SecondaryTapAsync(ClickOptions?, CancellationToken)


```csharp
public Task SecondaryTapAsync(ClickOptions? options = null, CancellationToken cancellationToken = default)
```


A right click on the node, or the platform's equivalent. [Modifiers](/api/E2E/ClickOptions/#E2E_ClickOptions_Modifiers) are held for it, as for `TapAsync`.
An engine with no secondary tap (a device, the document engine) fails with `UNSUPPORTED_CAPABILITY`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [ClickOptions](/api/E2E/ClickOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Locator_SelectOptionAsync_"></a>
<a id="E2E_Locator_SelectOptionAsync_E2E_SelectOption_E2E_ActionOptions_System_Threading_CancellationToken_"></a>

### SelectOptionAsync(SelectOption, ActionOptions?, CancellationToken)


```csharp
public Task SelectOptionAsync(SelectOption option, ActionOptions? options = null, CancellationToken cancellationToken = default)
```


Selects the option `option` names by its label, its value, or its index. A select takes one option per call.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `option` | [SelectOption](/api/E2E/SelectOption/) |  |
| `options` | [ActionOptions](/api/E2E/ActionOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

**Exceptions**

| Type | Condition |
| --- | --- |
| [TestException](/api/E2E/TestException/) | `INVALID_ARGUMENT` when `option` names none or more than one of the three, or an index below 0. |

<a id="E2E_Locator_SelectOptionAsync_System_String_E2E_ActionOptions_System_Threading_CancellationToken_"></a>

### SelectOptionAsync(string, ActionOptions?, CancellationToken)


```csharp
public Task SelectOptionAsync(string value, ActionOptions? options = null, CancellationToken cancellationToken = default)
```


Selects the option whose value or label is `value`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `value` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `options` | [ActionOptions](/api/E2E/ActionOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Locator_SetInputFilesAsync_"></a>
<a id="E2E_Locator_SetInputFilesAsync_E2E_FilePayload_E2E_ActionOptions_System_Threading_CancellationToken_"></a>

### SetInputFilesAsync(FilePayload, ActionOptions?, CancellationToken)


```csharp
public Task SetInputFilesAsync(FilePayload file, ActionOptions? options = null, CancellationToken cancellationToken = default)
```


Sets the files of exactly one file input, or of a control that opens a file chooser, from memory: `file` supplies its
bytes. The combined size must be less than 50 MiB; pass a path for larger files. Web only: an engine that does not declare
`setInputFilePayloads` fails with `UNSUPPORTED_CAPABILITY`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `file` | [FilePayload](/api/E2E/FilePayload/) |  |
| `options` | [ActionOptions](/api/E2E/ActionOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

**Exceptions**

| Type | Condition |
| --- | --- |
| [TestException](/api/E2E/TestException/) | `INVALID_ARGUMENT` for a blank name or a null MIME type or buffer, or payloads totaling 50 MiB or more. |

<a id="E2E_Locator_SetInputFilesAsync_System_Collections_Generic_IEnumerable_E2E_FilePayload__E2E_ActionOptions_System_Threading_CancellationToken_"></a>

### `SetInputFilesAsync(IEnumerable<FilePayload>, ActionOptions?, CancellationToken)`


```csharp
public Task SetInputFilesAsync(IEnumerable<FilePayload> files, ActionOptions? options = null, CancellationToken cancellationToken = default)
```


Sets the files of exactly one file input, or of a control that opens a file chooser, from memory: `file` supplies its
bytes. The combined size must be less than 50 MiB; pass a path for larger files. Web only: an engine that does not declare
`setInputFilePayloads` fails with `UNSUPPORTED_CAPABILITY`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `files` | [IEnumerable&lt;FilePayload&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ienumerable-1) |  |
| `options` | [ActionOptions](/api/E2E/ActionOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

**Exceptions**

| Type | Condition |
| --- | --- |
| [TestException](/api/E2E/TestException/) | `INVALID_ARGUMENT` for a blank name or a null MIME type or buffer, or payloads totaling 50 MiB or more. |

An empty list clears the input, as the paths overload does. Paths and payloads cannot be mixed: the types keep them apart.

<a id="E2E_Locator_SetInputFilesAsync_System_Collections_Generic_IEnumerable_System_String__E2E_ActionOptions_System_Threading_CancellationToken_"></a>

### `SetInputFilesAsync(IEnumerable<string>, ActionOptions?, CancellationToken)`


```csharp
public Task SetInputFilesAsync(IEnumerable<string> paths, ActionOptions? options = null, CancellationToken cancellationToken = default)
```


Sets the files of exactly one file input, or of a control that opens a file chooser; `path` resolves from the project root.
On the web it also takes a button that opens a file chooser. An empty list of paths clears the input and fires `input` and `change`. A button that opens none fails with `ACTION_FAILED`, caused by the engine's `NOT_ACTIONABLE`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `paths` | [IEnumerable&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ienumerable-1) |  |
| `options` | [ActionOptions](/api/E2E/ActionOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

**Exceptions**

| Type | Condition |
| --- | --- |
| [TestException](/api/E2E/TestException/) | `INVALID_ARGUMENT` on the web for a path that does not exist or sits under a directory the runner cannot search, before anything is clicked, or for several files given to an input without `multiple`. |
| [ArgumentException](https://learn.microsoft.com/dotnet/api/system.argumentexception) | `paths` has a blank entry (upstream's `INVALID_ARGUMENT`). |

An empty collection expression binds here, not to the payload overload.

<a id="E2E_Locator_SetInputFilesAsync_System_String_E2E_ActionOptions_System_Threading_CancellationToken_"></a>

### SetInputFilesAsync(string, ActionOptions?, CancellationToken)


```csharp
public Task SetInputFilesAsync(string path, ActionOptions? options = null, CancellationToken cancellationToken = default)
```


Sets the files of exactly one file input, or of a control that opens a file chooser; `path` resolves from the project root.
On the web it also takes a button that opens a file chooser. An empty list of paths clears the input and fires `input` and `change`. A button that opens none fails with `ACTION_FAILED`, caused by the engine's `NOT_ACTIONABLE`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `path` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `options` | [ActionOptions](/api/E2E/ActionOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

**Exceptions**

| Type | Condition |
| --- | --- |
| [TestException](/api/E2E/TestException/) | `INVALID_ARGUMENT` on the web for a path that does not exist or sits under a directory the runner cannot search, before anything is clicked, or for several files given to an input without `multiple`. |

<a id="E2E_Locator_SwipeAsync_"></a>
<a id="E2E_Locator_SwipeAsync_E2E_SwipeOptions_System_Threading_CancellationToken_"></a>

### SwipeAsync(SwipeOptions, CancellationToken)


```csharp
public Task SwipeAsync(SwipeOptions options, CancellationToken cancellationToken = default)
```


Scrolls the node [Distance](/api/E2E/SwipeOptions/#E2E_SwipeOptions_Distance) of its extent along [Direction](/api/E2E/SwipeOptions/#E2E_SwipeOptions_Direction), over
[Duration](/api/E2E/SwipeOptions/#E2E_SwipeOptions_Duration) on a touch device. The viewport swipe is the screen's.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [SwipeOptions](/api/E2E/SwipeOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Locator_TapAsync_"></a>
<a id="E2E_Locator_TapAsync_E2E_ActionOptions_System_Threading_CancellationToken_"></a>

### TapAsync(ActionOptions?, CancellationToken)


```csharp
public Task TapAsync(ActionOptions? options = null, CancellationToken cancellationToken = default)
```


Taps the node, waiting for exactly one enabled match.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [ActionOptions](/api/E2E/ActionOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Locator_TapAsync_E2E_ClickOptions_System_Threading_CancellationToken_"></a>

### TapAsync(ClickOptions?, CancellationToken)


```csharp
public Task TapAsync(ClickOptions? options, CancellationToken cancellationToken = default)
```


Taps the node. [Modifiers](/api/E2E/ClickOptions/#E2E_ClickOptions_Modifiers) are held for the tap, on an engine that declares
[TapModifiers](/api/E2E.Engine/EngineCapabilities/#E2E_Engine_EngineCapabilities_TapModifiers); any other engine refuses them with `UNSUPPORTED_CAPABILITY` before the node is resolved.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [ClickOptions](/api/E2E/ClickOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Locator_TapAsync_E2E_TapOptions_System_Threading_CancellationToken_"></a>

### TapAsync(TapOptions?, CancellationToken)


```csharp
public Task TapAsync(TapOptions? options, CancellationToken cancellationToken = default)
```


Taps the node, or, with [Position](/api/E2E/TapOptions/#E2E_TapOptions_Position), the point of its box at that offset from its top-left corner, inside its border on a document platform: the node is scrolled
into view when the engine can, its box is read, and the pointer is dispatched there with no other actionability check, except that
on iOS the engine still refuses a point the soft keyboard covers, or may cover, with `ACTION_FAILED`. That needs the
engine's `tap` pointer action. A node that never has a box fails with `LOCATOR_NOT_FOUND`, as `WaitForAsync` does.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [TapOptions](/api/E2E/TapOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Locator_TextContentAsync_"></a>
<a id="E2E_Locator_TextContentAsync_System_Threading_CancellationToken_"></a>

### TextContentAsync(CancellationToken)


```csharp
public Task<string?> TextContentAsync(CancellationToken cancellationToken = default)
```


Waits up to the action timeout for one match, then reads whitespace-normalized text once: the node's rendered text (`innerText` on the web), not its label. Null when the node has no text.
Does not retry for a value and does not verify an earlier `act`. Fails with `POLICY_DENIED` on a secure field.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_Locator_UncheckAsync_"></a>
<a id="E2E_Locator_UncheckAsync_E2E_ActionOptions_System_Threading_CancellationToken_"></a>

### UncheckAsync(ActionOptions?, CancellationToken)


```csharp
public Task UncheckAsync(ActionOptions? options = null, CancellationToken cancellationToken = default)
```


Unchecks a checkbox, switch, or `role="radio"` with one click. A checked radio button (on the web, a native one; on a device, any
radio) fails with `ACTION_FAILED`: only another radio in its group clears it. It also fails with `ACTION_FAILED` when the
control's checked state did not change after the click or tap before the timeout. A device control that stood among lookalikes, or that
the read after the tap cannot find, passes unconfirmed; only one found still in its old state fails, which includes a lookalike or a
control with its test id that takes its place. On a device, a matched toggle that exposes no checked state fails with
`UNSUPPORTED_CAPABILITY` before the tap, since it would flip blind.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [ActionOptions](/api/E2E/ActionOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_Locator_WaitForAsync_"></a>
<a id="E2E_Locator_WaitForAsync_E2E_LocatorWaitForOptions_System_Threading_CancellationToken_"></a>

### WaitForAsync(LocatorWaitForOptions?, CancellationToken)


```csharp
public Task WaitForAsync(LocatorWaitForOptions? options = null, CancellationToken cancellationToken = default)
```


Waits for [State](/api/E2E/LocatorWaitForOptions/#E2E_LocatorWaitForOptions_State), [Visible](/api/E2E/WaitForState/#E2E_WaitForState_Visible) by default:
[Attached](/api/E2E/WaitForState/#E2E_WaitForState_Attached) for one match, visible or not;
[Detached](/api/E2E/WaitForState/#E2E_WaitForState_Detached) for none; [Hidden](/api/E2E/WaitForState/#E2E_WaitForState_Hidden) for none
or a hidden one. The timeout defaults to the action timeout and fails with `LOCATOR_NOT_FOUND`.
More than one match fails at once. A pass verifies an earlier `act`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [LocatorWaitForOptions](/api/E2E/LocatorWaitForOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)
