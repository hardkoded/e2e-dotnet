---
title: "PromisedValueExpectation"
description: "Every value matcher of ValueExpectation<T>, run on what a Task settles with: Resolves hands the matcher the result, Rejects the exception. Upstream's Promise..."
editUrl: false
prev: false
next: false
sidebar:
  label: "PromisedValueExpectation"
  hidden: true
---

<a id="E2E_PromisedValueExpectation"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed class PromisedValueExpectation
```


Every value matcher of `ValueExpectation<T>`, run on what a [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task) settles with: `Resolves`
hands the matcher the result, `Rejects` the exception. Upstream's `PromisedValueExpectation`, from
`.resolves` and `.rejects`. Each matcher returns a [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task) to await. Inside a test the call is tracked like a poll: a
phase that returns without awaiting it fails with `STEP_NOT_AWAITED`, and the matcher is cancelled with the phase.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

Negation inverts the matcher and never the settling: `Not.ToBeAsync(1)` on `Resolves` still fails a task
that rejects. A value that is not a [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task) is `INVALID_ARGUMENT`. .NET has no thenable, so only a [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task) is taken.

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Expect/PromisedValueExpectation.cs)

## Properties

<a id="E2E_PromisedValueExpectation_Not_"></a>
<a id="E2E_PromisedValueExpectation_Not"></a>

### Not


```csharp
public PromisedValueExpectation Not { get; }
```


Inverts the matcher, never the settling.

**Value:** [PromisedValueExpectation](./)

## Methods

<a id="E2E_PromisedValueExpectation_ToBeAsync_"></a>
<a id="E2E_PromisedValueExpectation_ToBeAsync_System_Object_"></a>

### ToBeAsync(object?)


```csharp
public Task ToBeAsync(object? expected)
```


The matcher of the same name on `ValueExpectation<T>`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [object](https://learn.microsoft.com/dotnet/api/system.object) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PromisedValueExpectation_ToBeCloseToAsync_"></a>
<a id="E2E_PromisedValueExpectation_ToBeCloseToAsync_System_Double_System_Int32_"></a>

### ToBeCloseToAsync(double, int)


```csharp
public Task ToBeCloseToAsync(double expected, int digits = 2)
```


The matcher of the same name on `ValueExpectation<T>`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |
| `digits` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PromisedValueExpectation_ToBeDefinedAsync_"></a>
<a id="E2E_PromisedValueExpectation_ToBeDefinedAsync"></a>

### ToBeDefinedAsync()


```csharp
public Task ToBeDefinedAsync()
```


The matcher of the same name on `ValueExpectation<T>`.

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PromisedValueExpectation_ToBeFalsyAsync_"></a>
<a id="E2E_PromisedValueExpectation_ToBeFalsyAsync"></a>

### ToBeFalsyAsync()


```csharp
public Task ToBeFalsyAsync()
```


The matcher of the same name on `ValueExpectation<T>`.

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PromisedValueExpectation_ToBeGreaterThanAsync_"></a>
<a id="E2E_PromisedValueExpectation_ToBeGreaterThanAsync_System_Double_"></a>

### ToBeGreaterThanAsync(double)


```csharp
public Task ToBeGreaterThanAsync(double expected)
```


The matcher of the same name on `ValueExpectation<T>`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PromisedValueExpectation_ToBeGreaterThanAsync_System_Numerics_BigInteger_"></a>

### ToBeGreaterThanAsync(BigInteger)


```csharp
public Task ToBeGreaterThanAsync(BigInteger expected)
```


The matcher of the same name on `ValueExpectation<T>`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [BigInteger](https://learn.microsoft.com/dotnet/api/system.numerics.biginteger) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PromisedValueExpectation_ToBeGreaterThanOrEqualAsync_"></a>
<a id="E2E_PromisedValueExpectation_ToBeGreaterThanOrEqualAsync_System_Double_"></a>

### ToBeGreaterThanOrEqualAsync(double)


```csharp
public Task ToBeGreaterThanOrEqualAsync(double expected)
```


The matcher of the same name on `ValueExpectation<T>`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PromisedValueExpectation_ToBeGreaterThanOrEqualAsync_System_Numerics_BigInteger_"></a>

### ToBeGreaterThanOrEqualAsync(BigInteger)


```csharp
public Task ToBeGreaterThanOrEqualAsync(BigInteger expected)
```


The matcher of the same name on `ValueExpectation<T>`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [BigInteger](https://learn.microsoft.com/dotnet/api/system.numerics.biginteger) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PromisedValueExpectation_ToBeInstanceOfAsync_"></a>
<a id="E2E_PromisedValueExpectation_ToBeInstanceOfAsync_System_Type_"></a>

### ToBeInstanceOfAsync(Type)


```csharp
public Task ToBeInstanceOfAsync(Type expected)
```


The matcher of the same name on `ValueExpectation<T>`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [Type](https://learn.microsoft.com/dotnet/api/system.type) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PromisedValueExpectation_ToBeInstanceOfAsync__1"></a>

### `ToBeInstanceOfAsync<TClass>()`


```csharp
public Task ToBeInstanceOfAsync<TClass>()
```


The matcher of the same name on `ValueExpectation<T>`.

**Type parameters**

| Name | Description |
| --- | --- |
| `TClass` |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PromisedValueExpectation_ToBeLessThanAsync_"></a>
<a id="E2E_PromisedValueExpectation_ToBeLessThanAsync_System_Double_"></a>

### ToBeLessThanAsync(double)


```csharp
public Task ToBeLessThanAsync(double expected)
```


The matcher of the same name on `ValueExpectation<T>`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PromisedValueExpectation_ToBeLessThanAsync_System_Numerics_BigInteger_"></a>

### ToBeLessThanAsync(BigInteger)


```csharp
public Task ToBeLessThanAsync(BigInteger expected)
```


The matcher of the same name on `ValueExpectation<T>`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [BigInteger](https://learn.microsoft.com/dotnet/api/system.numerics.biginteger) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PromisedValueExpectation_ToBeLessThanOrEqualAsync_"></a>
<a id="E2E_PromisedValueExpectation_ToBeLessThanOrEqualAsync_System_Double_"></a>

### ToBeLessThanOrEqualAsync(double)


```csharp
public Task ToBeLessThanOrEqualAsync(double expected)
```


The matcher of the same name on `ValueExpectation<T>`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PromisedValueExpectation_ToBeLessThanOrEqualAsync_System_Numerics_BigInteger_"></a>

### ToBeLessThanOrEqualAsync(BigInteger)


```csharp
public Task ToBeLessThanOrEqualAsync(BigInteger expected)
```


The matcher of the same name on `ValueExpectation<T>`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [BigInteger](https://learn.microsoft.com/dotnet/api/system.numerics.biginteger) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PromisedValueExpectation_ToBeNullAsync_"></a>
<a id="E2E_PromisedValueExpectation_ToBeNullAsync"></a>

### ToBeNullAsync()


```csharp
public Task ToBeNullAsync()
```


The matcher of the same name on `ValueExpectation<T>`.

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PromisedValueExpectation_ToBeOKAsync_"></a>
<a id="E2E_PromisedValueExpectation_ToBeOKAsync"></a>

### ToBeOKAsync()


```csharp
public Task ToBeOKAsync()
```


The matcher of the same name on `ValueExpectation<T>`.

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PromisedValueExpectation_ToBeTruthyAsync_"></a>
<a id="E2E_PromisedValueExpectation_ToBeTruthyAsync"></a>

### ToBeTruthyAsync()


```csharp
public Task ToBeTruthyAsync()
```


The matcher of the same name on `ValueExpectation<T>`.

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PromisedValueExpectation_ToBeUndefinedAsync_"></a>
<a id="E2E_PromisedValueExpectation_ToBeUndefinedAsync"></a>

### ToBeUndefinedAsync()


```csharp
public Task ToBeUndefinedAsync()
```


The matcher of the same name on `ValueExpectation<T>`.

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PromisedValueExpectation_ToContainAsync_"></a>
<a id="E2E_PromisedValueExpectation_ToContainAsync_System_Object_"></a>

### ToContainAsync(object?)


```csharp
public Task ToContainAsync(object? expected)
```


The matcher of the same name on `ValueExpectation<T>`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [object](https://learn.microsoft.com/dotnet/api/system.object) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PromisedValueExpectation_ToContainEqualAsync_"></a>
<a id="E2E_PromisedValueExpectation_ToContainEqualAsync_System_Object_"></a>

### ToContainEqualAsync(object?)


```csharp
public Task ToContainEqualAsync(object? expected)
```


The matcher of the same name on `ValueExpectation<T>`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [object](https://learn.microsoft.com/dotnet/api/system.object) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PromisedValueExpectation_ToEqualAsync_"></a>
<a id="E2E_PromisedValueExpectation_ToEqualAsync_System_Object_"></a>

### ToEqualAsync(object?)


```csharp
public Task ToEqualAsync(object? expected)
```


The matcher of the same name on `ValueExpectation<T>`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [object](https://learn.microsoft.com/dotnet/api/system.object) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PromisedValueExpectation_ToHaveLengthAsync_"></a>
<a id="E2E_PromisedValueExpectation_ToHaveLengthAsync_System_Int32_"></a>

### ToHaveLengthAsync(int)


```csharp
public Task ToHaveLengthAsync(int expected)
```


The matcher of the same name on `ValueExpectation<T>`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PromisedValueExpectation_ToHavePropertyAsync_"></a>
<a id="E2E_PromisedValueExpectation_ToHavePropertyAsync_System_Collections_Generic_IReadOnlyList_System_Object__"></a>

### `ToHavePropertyAsync(IReadOnlyList<object>)`


```csharp
public Task ToHavePropertyAsync(IReadOnlyList<object> path)
```


The matcher of the same name on `ValueExpectation<T>`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `path` | [IReadOnlyList&lt;object&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PromisedValueExpectation_ToHavePropertyAsync_System_Collections_Generic_IReadOnlyList_System_Object__System_Object_"></a>

### `ToHavePropertyAsync(IReadOnlyList<object>, object?)`


```csharp
public Task ToHavePropertyAsync(IReadOnlyList<object> path, object? expected)
```


The matcher of the same name on `ValueExpectation<T>`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `path` | [IReadOnlyList&lt;object&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1) |  |
| `expected` | [object](https://learn.microsoft.com/dotnet/api/system.object) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PromisedValueExpectation_ToHavePropertyAsync_System_String_"></a>

### ToHavePropertyAsync(string)


```csharp
public Task ToHavePropertyAsync(string path)
```


The matcher of the same name on `ValueExpectation<T>`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `path` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PromisedValueExpectation_ToHavePropertyAsync_System_String_System_Object_"></a>

### ToHavePropertyAsync(string, object?)


```csharp
public Task ToHavePropertyAsync(string path, object? expected)
```


The matcher of the same name on `ValueExpectation<T>`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `path` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `expected` | [object](https://learn.microsoft.com/dotnet/api/system.object) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PromisedValueExpectation_ToMatchAsync_"></a>
<a id="E2E_PromisedValueExpectation_ToMatchAsync_System_String_"></a>

### ToMatchAsync(string)


```csharp
public Task ToMatchAsync(string expected)
```


The matcher of the same name on `ValueExpectation<T>`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PromisedValueExpectation_ToMatchAsync_System_Text_RegularExpressions_Regex_"></a>

### ToMatchAsync(Regex)


```csharp
public Task ToMatchAsync(Regex expected)
```


The matcher of the same name on `ValueExpectation<T>`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [Regex](https://learn.microsoft.com/dotnet/api/system.text.regularexpressions.regex) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PromisedValueExpectation_ToMatchObjectAsync_"></a>
<a id="E2E_PromisedValueExpectation_ToMatchObjectAsync_System_Object_"></a>

### ToMatchObjectAsync(object)


```csharp
public Task ToMatchObjectAsync(object expected)
```


The matcher of the same name on `ValueExpectation<T>`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [object](https://learn.microsoft.com/dotnet/api/system.object) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PromisedValueExpectation_ToMatchSchemaAsync_"></a>
<a id="E2E_PromisedValueExpectation_ToMatchSchemaAsync__1_E2E_StandardSchemaV1___0__"></a>

### `ToMatchSchemaAsync<TOutput>(StandardSchemaV1<TOutput>)`


```csharp
public Task<TOutput?> ToMatchSchemaAsync<TOutput>(StandardSchemaV1<TOutput> schema)
```


The matcher of the same name on `ValueExpectation<T>`: returns the schema's output, or `default(TOutput)` (`null` for a reference type, `0` for an int) after a kept failure or when negated.

**Type parameters**

| Name | Description |
| --- | --- |
| `TOutput` |  |

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `schema` | `StandardSchemaV1<TOutput>` |  |

**Returns:** [Task&lt;TOutput&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

<a id="E2E_PromisedValueExpectation_ToStrictEqualAsync_"></a>
<a id="E2E_PromisedValueExpectation_ToStrictEqualAsync_System_Object_"></a>

### ToStrictEqualAsync(object?)


```csharp
public Task ToStrictEqualAsync(object? expected)
```


The matcher of the same name on `ValueExpectation<T>`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [object](https://learn.microsoft.com/dotnet/api/system.object) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PromisedValueExpectation_ToThrowAsync_"></a>
<a id="E2E_PromisedValueExpectation_ToThrowAsync"></a>

### ToThrowAsync()


```csharp
public Task ToThrowAsync()
```


`ToThrow` on the settled value. After `Rejects` the exception is
checked as it is, without a call. After `Resolves` an exception counts as thrown, any other value as
nothing thrown, and a function is called.

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PromisedValueExpectation_ToThrowAsync_E2E_AsymmetricMatcher_"></a>

### ToThrowAsync(AsymmetricMatcher)


```csharp
public Task ToThrowAsync(AsymmetricMatcher expected)
```


`ToThrow` on the settled value. After `Rejects` the exception is
checked as it is, without a call. After `Resolves` an exception counts as thrown, any other value as
nothing thrown, and a function is called.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [AsymmetricMatcher](/api/E2E/AsymmetricMatcher/) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PromisedValueExpectation_ToThrowAsync_System_Exception_"></a>

### ToThrowAsync(Exception)


```csharp
public Task ToThrowAsync(Exception expected)
```


`ToThrow` on the settled value. After `Rejects` the exception is
checked as it is, without a call. After `Resolves` an exception counts as thrown, any other value as
nothing thrown, and a function is called.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [Exception](https://learn.microsoft.com/dotnet/api/system.exception) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PromisedValueExpectation_ToThrowAsync_System_String_"></a>

### ToThrowAsync(string)


```csharp
public Task ToThrowAsync(string expected)
```


`ToThrow` on the settled value. After `Rejects` the exception is
checked as it is, without a call. After `Resolves` an exception counts as thrown, any other value as
nothing thrown, and a function is called.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PromisedValueExpectation_ToThrowAsync_System_Text_RegularExpressions_Regex_"></a>

### ToThrowAsync(Regex)


```csharp
public Task ToThrowAsync(Regex expected)
```


`ToThrow` on the settled value. After `Rejects` the exception is
checked as it is, without a call. After `Resolves` an exception counts as thrown, any other value as
nothing thrown, and a function is called.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [Regex](https://learn.microsoft.com/dotnet/api/system.text.regularexpressions.regex) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PromisedValueExpectation_ToThrowAsync_System_Type_"></a>

### ToThrowAsync(Type)


```csharp
public Task ToThrowAsync(Type expected)
```


`ToThrow` on the settled value. After `Rejects` the exception is
checked as it is, without a call. After `Resolves` an exception counts as thrown, any other value as
nothing thrown, and a function is called.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [Type](https://learn.microsoft.com/dotnet/api/system.type) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PromisedValueExpectation_ToThrowAsync__1"></a>

### `ToThrowAsync<TException>()`


```csharp
public Task ToThrowAsync<TException>() where TException : Exception
```


`ToThrow` on the settled value. After `Rejects` the exception is
checked as it is, without a call. After `Resolves` an exception counts as thrown, any other value as
nothing thrown, and a function is called.

**Type parameters**

| Name | Description |
| --- | --- |
| `TException` |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)
