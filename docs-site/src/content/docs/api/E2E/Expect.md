---
title: "Expect"
description: "Polling assertions for a Locator, expect.soft, and expect.poll, and the value matchers of expect(value) (Expect.That(value)). A passing locator assertion ver..."
editUrl: false
prev: false
next: false
sidebar:
  label: "Expect"
  hidden: true
---

<a id="E2E_Expect"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public static class Expect
```


Polling assertions for a [Locator](/api/E2E/Locator/), `expect.soft`, and
`expect.poll`, and the value matchers of `expect(value)`
(`Expect.That(value)`). A passing locator assertion verifies the previous
`agent.act`.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Expect/Expect.cs)

## Properties

<a id="E2E_Expect_Undefined_"></a>
<a id="E2E_Expect_Undefined"></a>

### Undefined


```csharp
public static object Undefined { get; }
```


JavaScript's `undefined`, as a value a test passes (.NET-only: C# has no `undefined`). `null` is only `null`:
`Expect.That(null).ToBeDefined()` passes, `Expect.That(Expect.Undefined).ToBeDefined()` fails, and `ToEqual` ignores a
member that holds it, as upstream ignores an `undefined` property.

**Value:** [object](https://learn.microsoft.com/dotnet/api/system.object)

## Methods

<a id="E2E_Expect_Any_"></a>
<a id="E2E_Expect_Any_System_Type_"></a>

### Any(Type)


```csharp
public static AsymmetricMatcher Any(Type sample)
```


Matches any instance of `sample` (any number type for a number type), inside `ToEqual` and the other structural matchers. `typeof(object)` also matches `null`, as upstream's `expect.any(Object)` does.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `sample` | [Type](https://learn.microsoft.com/dotnet/api/system.type) |  |

**Returns:** [AsymmetricMatcher](/api/E2E/AsymmetricMatcher/)

<a id="E2E_Expect_Anything_"></a>
<a id="E2E_Expect_Anything"></a>

### Anything()


```csharp
public static AsymmetricMatcher Anything()
```


Matches everything but `null` and [Undefined](#E2E_Expect_Undefined).

**Returns:** [AsymmetricMatcher](/api/E2E/AsymmetricMatcher/)

<a id="E2E_Expect_ArrayContaining_"></a>
<a id="E2E_Expect_ArrayContaining_System_Collections_Generic_IReadOnlyList_System_Object__"></a>

### `ArrayContaining(IReadOnlyList<object?>)`


```csharp
public static AsymmetricMatcher ArrayContaining(IReadOnlyList<object?> sample)
```


Matches an array that holds every element of `sample`, in any order.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `sample` | [IReadOnlyList&lt;object&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1) |  |

**Returns:** [AsymmetricMatcher](/api/E2E/AsymmetricMatcher/)

<a id="E2E_Expect_CloseTo_"></a>
<a id="E2E_Expect_CloseTo_System_Double_System_Int32_"></a>

### CloseTo(double, int)


```csharp
public static AsymmetricMatcher CloseTo(double expected, int digits = 2)
```


Matches a number within `digits` decimal digits of `expected`, inside `ToEqual` and the other
structural matchers, by the rule of `ToBeCloseTo`: the difference must be under half a unit
of the last kept digit. Upstream's `expect.closeTo`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |
| `digits` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |

**Returns:** [AsymmetricMatcher](/api/E2E/AsymmetricMatcher/)

**Exceptions**

| Type | Condition |
| --- | --- |
| [TestException](/api/E2E/TestException/) | `INVALID_ARGUMENT` when `digits` is negative. |

<a id="E2E_Expect_ObjectContaining_"></a>
<a id="E2E_Expect_ObjectContaining_System_Object_"></a>

### ObjectContaining(object)


```csharp
public static AsymmetricMatcher ObjectContaining(object sample)
```


Matches an object that has every member of `sample`, equal by `ToEqual` rules.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `sample` | [object](https://learn.microsoft.com/dotnet/api/system.object) |  |

**Returns:** [AsymmetricMatcher](/api/E2E/AsymmetricMatcher/)

<a id="E2E_Expect_Of_"></a>
<a id="E2E_Expect_Of__1_System_Object_"></a>

### `Of<TSurface>(object)`


```csharp
public static TSurface Of<TSurface>(object member) where TSurface : class
```


The matchers an engine attached to `member` with `Expectable<T>`, as `TSurface`:
upstream's `expect(member)` reads that surface where a TypeScript type brands the member. .NET-only name: `That<T>(T)` already
takes every object as a value, and a C# overload cannot tell an expectable one from another.

**Type parameters**

| Name | Description |
| --- | --- |
| `TSurface` |  |

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `member` | [object](https://learn.microsoft.com/dotnet/api/system.object) |  |

**Returns:** `TSurface`

**Exceptions**

| Type | Condition |
| --- | --- |
| [TestException](/api/E2E/TestException/) | `INVALID_ARGUMENT`: `member` has no expectation surface, or one of another type. |

<a id="E2E_Expect_Poll_"></a>
<a id="E2E_Expect_Poll__1_System_Func_System_Threading_CancellationToken_System_Threading_Tasks_Task___0___E2E_PollOptions_"></a>

### `Poll<T>(Func<CancellationToken, Task<T>>, PollOptions?)`


```csharp
public static PollExpectation<T> Poll<T>(Func<CancellationToken, Task<T>> read, PollOptions? options = null)
```


Re-reads `read` until the chosen matcher holds or the timeout passes.

**Type parameters**

| Name | Description |
| --- | --- |
| `T` |  |

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `read` | [Func&lt;CancellationToken, Task&lt;T&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-2) |  |
| `options` | [PollOptions](/api/E2E/PollOptions/) |  |

**Returns:** `PollExpectation<T>`

<a id="E2E_Expect_Poll__1_System_Func_System_Threading_Tasks_Task___0___E2E_PollOptions_"></a>

### `Poll<T>(Func<Task<T>>, PollOptions?)`


```csharp
public static PollExpectation<T> Poll<T>(Func<Task<T>> read, PollOptions? options = null)
```


Re-reads `read` until the chosen matcher holds or the timeout passes.

**Type parameters**

| Name | Description |
| --- | --- |
| `T` |  |

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `read` | [Func&lt;Task&lt;T&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.func-1) |  |
| `options` | [PollOptions](/api/E2E/PollOptions/) |  |

**Returns:** `PollExpectation<T>`

<a id="E2E_Expect_Poll__1_System_Func___0__E2E_PollOptions_"></a>

### `Poll<T>(Func<T>, PollOptions?)`


```csharp
public static PollExpectation<T> Poll<T>(Func<T> read, PollOptions? options = null)
```


Re-reads `read` until the chosen matcher holds or the timeout passes.

**Type parameters**

| Name | Description |
| --- | --- |
| `T` |  |

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `read` | [Func&lt;T&gt;](https://learn.microsoft.com/dotnet/api/system.func-1) |  |
| `options` | [PollOptions](/api/E2E/PollOptions/) |  |

**Returns:** `PollExpectation<T>`

<a id="E2E_Expect_Soft_"></a>
<a id="E2E_Expect_Soft_E2E_Locator_System_String_"></a>

### Soft(Locator, string?)


```csharp
public static SoftLocatorExpect Soft(Locator locator, string? message = null)
```


The locator matchers, but a failure is kept on the session instead of
thrown and the body runs on. The test fails at the end with every kept
failure. `E2ETest` records each one as an NUnit assertion failure.
`message` opens every failure, as `That` does.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `locator` | [Locator](/api/E2E/Locator/) |  |
| `message` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [SoftLocatorExpect](/api/E2E/SoftLocatorExpect/)

<a id="E2E_Expect_Soft_E2E_Screen_System_Action_System_String_"></a>

### Soft(Screen, Action, string?)


```csharp
public static SoftValueExpectation<Action> Soft(Screen screen, Action block, string? message = null)
```


A block to retry with `ToPassAsync`, which keeps a timeout on
`screen`'s session instead of throwing it: upstream's `expect.soft(fn)`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `screen` | [Screen](/api/E2E/Screen/) |  |
| `block` | [Action](https://learn.microsoft.com/dotnet/api/system.action) |  |
| `message` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** `SoftValueExpectation<Action>`

<a id="E2E_Expect_Soft_E2E_Screen_System_Func_System_Threading_CancellationToken_System_Threading_Tasks_Task__System_String_"></a>

### `Soft(Screen, Func<CancellationToken, Task>, string?)`


```csharp
public static SoftValueExpectation<Func<CancellationToken, Task>> Soft(Screen screen, Func<CancellationToken, Task> block, string? message = null)
```


A block to retry with `ToPassAsync`, which keeps a timeout on
`screen`'s session instead of throwing it: upstream's `expect.soft(fn)`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `screen` | [Screen](/api/E2E/Screen/) |  |
| `block` | [Func&lt;CancellationToken, Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-2) |  |
| `message` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** `SoftValueExpectation<Func<CancellationToken, Task>>`

<a id="E2E_Expect_Soft_E2E_Screen_System_Func_System_Threading_Tasks_Task__System_String_"></a>

### `Soft(Screen, Func<Task>, string?)`


```csharp
public static SoftValueExpectation<Func<Task>> Soft(Screen screen, Func<Task> block, string? message = null)
```


A block to retry with `ToPassAsync`, which keeps a timeout on
`screen`'s session instead of throwing it: upstream's `expect.soft(fn)`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `screen` | [Screen](/api/E2E/Screen/) |  |
| `block` | [Func&lt;Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-1) |  |
| `message` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** `SoftValueExpectation<Func<Task>>`

<a id="E2E_Expect_Soft_E2E_Screen_System_String_"></a>

### Soft(Screen, string?)


```csharp
public static SoftScreenExpect Soft(Screen screen, string? message = null)
```


The screen matcher, but a failure is kept as `Soft` keeps one.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `screen` | [Screen](/api/E2E/Screen/) |  |
| `message` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [SoftScreenExpect](/api/E2E/SoftScreenExpect/)

<a id="E2E_Expect_Soft_E2E_WebContext_"></a>

### Soft(WebContext)


```csharp
public static SoftBrowserExpect Soft(WebContext context)
```


The context matchers of [That(WebContext)](#E2E_Expect_That_E2E_WebContext_), but a failure is kept as `Soft` keeps one.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `context` | [WebContext](/api/E2E/WebContext/) |  |

**Returns:** [SoftBrowserExpect](/api/E2E/SoftBrowserExpect/)

<a id="E2E_Expect_Soft_E2E_WindowScreen_System_String_"></a>

### Soft(WindowScreen, string?)


```csharp
public static SoftScreenExpect Soft(WindowScreen screen, string? message = null)
```


The screen matcher, but a failure is kept as `Soft` keeps one.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `screen` | [WindowScreen](/api/E2E/WindowScreen/) |  |
| `message` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [SoftScreenExpect](/api/E2E/SoftScreenExpect/)

<a id="E2E_Expect_Soft__1_E2E_Screen___0_System_String_"></a>

### `Soft<T>(Screen, T, string?)`


```csharp
public static SoftValueExpectation<T> Soft<T>(Screen screen, T actual, string? message = null)
```


The value matchers, but a failure is kept on `screen`'s session instead of thrown, as `Soft`
keeps one. Upstream's `expect.soft(value)` finds the running attempt on its own; a .NET call has no ambient attempt, so it names the session
through its screen.

**Type parameters**

| Name | Description |
| --- | --- |
| `T` |  |

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `screen` | [Screen](/api/E2E/Screen/) |  |
| `actual` | `T` |  |
| `message` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** `SoftValueExpectation<T>`

<a id="E2E_Expect_StringContaining_"></a>
<a id="E2E_Expect_StringContaining_System_String_"></a>

### StringContaining(string)


```csharp
public static AsymmetricMatcher StringContaining(string sample)
```


Matches a string that contains `sample`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `sample` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [AsymmetricMatcher](/api/E2E/AsymmetricMatcher/)

<a id="E2E_Expect_StringMatching_"></a>
<a id="E2E_Expect_StringMatching_System_String_"></a>

### StringMatching(string)


```csharp
public static AsymmetricMatcher StringMatching(string sample)
```


Matches a string that matches `sample`, read as a regular expression.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `sample` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [AsymmetricMatcher](/api/E2E/AsymmetricMatcher/)

<a id="E2E_Expect_StringMatching_System_Text_RegularExpressions_Regex_"></a>

### StringMatching(Regex)


```csharp
public static AsymmetricMatcher StringMatching(Regex sample)
```


Matches a string that matches `sample`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `sample` | [Regex](https://learn.microsoft.com/dotnet/api/system.text.regularexpressions.regex) |  |

**Returns:** [AsymmetricMatcher](/api/E2E/AsymmetricMatcher/)

<a id="E2E_Expect_That_"></a>
<a id="E2E_Expect_That_E2E_Locator_System_String_"></a>

### That(Locator, string?)


```csharp
public static LocatorExpect That(Locator locator, string? message = null)
```


Waits for `locator` with [LocatorExpect](/api/E2E/LocatorExpect/). `message` opens every failure of the check,
`Not` included, and the `LOCATOR_AMBIGUOUS` error.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `locator` | [Locator](/api/E2E/Locator/) |  |
| `message` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [LocatorExpect](/api/E2E/LocatorExpect/)

<a id="E2E_Expect_That_E2E_Screen_System_String_"></a>

### That(Screen, string?)


```csharp
public static ScreenExpect That(Screen screen, string? message = null)
```


Compares the whole screen against a stored screenshot with `ToHaveScreenshotAsync`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `screen` | [Screen](/api/E2E/Screen/) |  |
| `message` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [ScreenExpect](/api/E2E/ScreenExpect/)

<a id="E2E_Expect_That_E2E_WebContext_"></a>

### That(WebContext)


```csharp
public static BrowserExpect That(WebContext context)
```


Waits for the context's URL or title with [BrowserExpect](/api/E2E/BrowserExpect/). Upstream's `expect(context)` on a web target.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `context` | [WebContext](/api/E2E/WebContext/) |  |

**Returns:** [BrowserExpect](/api/E2E/BrowserExpect/)

<a id="E2E_Expect_That_E2E_WindowScreen_System_String_"></a>

### That(WindowScreen, string?)


```csharp
public static ScreenExpect That(WindowScreen screen, string? message = null)
```


Compares the whole screen against a stored screenshot with `ToHaveScreenshotAsync`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `screen` | [WindowScreen](/api/E2E/WindowScreen/) |  |
| `message` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [ScreenExpect](/api/E2E/ScreenExpect/)

<a id="E2E_Expect_That_System_Action_System_String_"></a>

### That(Action, string?)


```csharp
public static ValueExpectation<Action> That(Action block, string? message = null)
```


A block to retry with `ToPassAsync`: upstream's `expect(fn)`.
`message` opens every failure of the check.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `block` | [Action](https://learn.microsoft.com/dotnet/api/system.action) |  |
| `message` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** `ValueExpectation<Action>`

<a id="E2E_Expect_That_System_Func_System_Threading_CancellationToken_System_Threading_Tasks_Task__System_String_"></a>

### `That(Func<CancellationToken, Task>, string?)`


```csharp
public static ValueExpectation<Func<CancellationToken, Task>> That(Func<CancellationToken, Task> block, string? message = null)
```


A block to retry with `ToPassAsync`: upstream's `expect(fn)`.
`message` opens every failure of the check.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `block` | [Func&lt;CancellationToken, Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-2) |  |
| `message` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** `ValueExpectation<Func<CancellationToken, Task>>`

<a id="E2E_Expect_That_System_Func_System_Threading_Tasks_Task__System_String_"></a>

### `That(Func<Task>, string?)`


```csharp
public static ValueExpectation<Func<Task>> That(Func<Task> block, string? message = null)
```


A block to retry with `ToPassAsync`: upstream's `expect(fn)`.
`message` opens every failure of the check.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `block` | [Func&lt;Task&gt;](https://learn.microsoft.com/dotnet/api/system.func-1) |  |
| `message` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** `ValueExpectation<Func<Task>>`

<a id="E2E_Expect_That__1___0_System_String_"></a>

### `That<T>(T, string?)`


```csharp
public static ValueExpectation<T> That<T>(T actual, string? message = null)
```


Synchronous matchers over a plain value, such as `Expect.That(links, "the playground lists its pages").ToBeGreaterThanOrEqual(2)`.
`message` opens every failure of the check.

**Type parameters**

| Name | Description |
| --- | --- |
| `T` |  |

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `actual` | `T` |  |
| `message` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** `ValueExpectation<T>`
