---
title: "PollExpectation<T>"
description: "Re-reads a value until the chosen matcher holds or the timeout passes. A read that throws is retried, and its error is reported if the poll times out. A matc..."
editUrl: false
prev: false
next: false
sidebar:
  label: "PollExpectation<T>"
  hidden: true
---

<a id="E2E_PollExpectation_1"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed class PollExpectation<T>
```


Re-reads a value until the chosen matcher holds or the timeout passes. A
read that throws is retried, and its error is reported if the poll times
out. A matcher that refuses the read value's type counts as not yet. With NUnit,
`ToMatchAsync` from `E2E.NUnit` takes any NUnit constraint.

**Type parameters**

| Name | Description |
| --- | --- |
| `T` |  |

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Expect/Poll.cs)

## Properties

<a id="E2E_PollExpectation_1_Not_"></a>
<a id="E2E_PollExpectation_1_Not"></a>

### Not


```csharp
public PollExpectation<T> Not { get; }
```


The same matchers, negated.

**Value:** [PollExpectation&lt;T&gt;](./)

## Methods

<a id="E2E_PollExpectation_1_ToBeAsync_"></a>
<a id="E2E_PollExpectation_1_ToBeAsync__0_System_Threading_CancellationToken_"></a>

### ToBeAsync(T, CancellationToken)


```csharp
public Task ToBeAsync(T expected, CancellationToken cancellationToken = default)
```


Passes when the read value equals `expected` by `Default`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | `T` |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PollExpectation_1_ToBeInstanceOfAsync_"></a>
<a id="E2E_PollExpectation_1_ToBeInstanceOfAsync_System_Type_System_Threading_CancellationToken_"></a>

### ToBeInstanceOfAsync(Type, CancellationToken)


```csharp
public Task ToBeInstanceOfAsync(Type expected, CancellationToken cancellationToken = default)
```


The matcher of the same name on `ValueExpectation&lt;T&gt;`: `toBeInstanceOf`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [Type](https://learn.microsoft.com/dotnet/api/system.type) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PollExpectation_1_ToBeInstanceOfAsync__1_System_Threading_CancellationToken_"></a>

### `ToBeInstanceOfAsync<TClass>(CancellationToken)`


```csharp
public Task ToBeInstanceOfAsync<TClass>(CancellationToken cancellationToken = default)
```


The matcher of the same name on `ValueExpectation&lt;T&gt;`: `toBeInstanceOf`.

**Type parameters**

| Name | Description |
| --- | --- |
| `TClass` |  |

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PollExpectation_1_ToContainEqualAsync_"></a>
<a id="E2E_PollExpectation_1_ToContainEqualAsync_System_Object_System_Threading_CancellationToken_"></a>

### ToContainEqualAsync(object?, CancellationToken)


```csharp
public Task ToContainEqualAsync(object? expected, CancellationToken cancellationToken = default)
```


The matcher of the same name on `ValueExpectation&lt;T&gt;`: `toContainEqual`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [object](https://learn.microsoft.com/dotnet/api/system.object) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PollExpectation_1_ToSatisfyAsync_"></a>
<a id="E2E_PollExpectation_1_ToSatisfyAsync_System_Func__0_System_Boolean__System_String_System_Threading_CancellationToken_"></a>

### `ToSatisfyAsync(Func<T, bool>, string?, CancellationToken)`


```csharp
public Task ToSatisfyAsync(Func<T, bool> predicate, string? description = null, CancellationToken cancellationToken = default)
```


Passes when `predicate` returns true for the read value. `description` names the condition in the error.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `predicate` | [Func&lt;T, bool&gt;](https://learn.microsoft.com/dotnet/api/system.func-2) |  |
| `description` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PollExpectation_1_ToStrictEqualAsync_"></a>
<a id="E2E_PollExpectation_1_ToStrictEqualAsync_System_Object_System_Threading_CancellationToken_"></a>

### ToStrictEqualAsync(object?, CancellationToken)


```csharp
public Task ToStrictEqualAsync(object? expected, CancellationToken cancellationToken = default)
```


The matcher of the same name on `ValueExpectation&lt;T&gt;`: `toStrictEqual`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [object](https://learn.microsoft.com/dotnet/api/system.object) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PollExpectation_1_ToThrowAsync_"></a>
<a id="E2E_PollExpectation_1_ToThrowAsync_E2E_AsymmetricMatcher_System_Threading_CancellationToken_"></a>

### ToThrowAsync(AsymmetricMatcher, CancellationToken)


```csharp
public Task ToThrowAsync(AsymmetricMatcher expected, CancellationToken cancellationToken = default)
```


The matcher of the same name on `ValueExpectation&lt;T&gt;`: `toThrow` with an asymmetric matcher.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [AsymmetricMatcher](/api/E2E/AsymmetricMatcher/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PollExpectation_1_ToThrowAsync_System_Exception_System_Threading_CancellationToken_"></a>

### ToThrowAsync(Exception, CancellationToken)


```csharp
public Task ToThrowAsync(Exception expected, CancellationToken cancellationToken = default)
```


The matcher of the same name on `ValueExpectation&lt;T&gt;`: `toThrow` with an exception.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [Exception](https://learn.microsoft.com/dotnet/api/system.exception) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PollExpectation_1_ToThrowAsync_System_String_System_Threading_CancellationToken_"></a>

### ToThrowAsync(string, CancellationToken)


```csharp
public Task ToThrowAsync(string expected, CancellationToken cancellationToken = default)
```


The matcher of the same name on `ValueExpectation&lt;T&gt;`: `toThrow` with a message.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PollExpectation_1_ToThrowAsync_System_Text_RegularExpressions_Regex_System_Threading_CancellationToken_"></a>

### ToThrowAsync(Regex, CancellationToken)


```csharp
public Task ToThrowAsync(Regex expected, CancellationToken cancellationToken = default)
```


The matcher of the same name on `ValueExpectation&lt;T&gt;`: `toThrow` with a pattern.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [Regex](https://learn.microsoft.com/dotnet/api/system.text.regularexpressions.regex) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PollExpectation_1_ToThrowAsync_System_Threading_CancellationToken_"></a>

### ToThrowAsync(CancellationToken)


```csharp
public Task ToThrowAsync(CancellationToken cancellationToken = default)
```


The matcher of the same name on `ValueExpectation&lt;T&gt;`: `toThrow`, on a read that returns a delegate.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PollExpectation_1_ToThrowAsync_System_Type_System_Threading_CancellationToken_"></a>

### ToThrowAsync(Type, CancellationToken)


```csharp
public Task ToThrowAsync(Type expected, CancellationToken cancellationToken = default)
```


The matcher of the same name on `ValueExpectation&lt;T&gt;`: `toThrow` with an exception type.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [Type](https://learn.microsoft.com/dotnet/api/system.type) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PollExpectation_1_ToThrowAsync__1_System_Threading_CancellationToken_"></a>

### `ToThrowAsync<TException>(CancellationToken)`


```csharp
public Task ToThrowAsync<TException>(CancellationToken cancellationToken = default) where TException : Exception
```


The matcher of the same name on `ValueExpectation&lt;T&gt;`: `toThrow` with an exception type.

**Type parameters**

| Name | Description |
| --- | --- |
| `TException` |  |

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)
