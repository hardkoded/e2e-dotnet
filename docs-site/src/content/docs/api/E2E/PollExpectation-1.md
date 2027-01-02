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

<a id="E2E_PollExpectation_1_ToBeCloseToAsync_"></a>
<a id="E2E_PollExpectation_1_ToBeCloseToAsync_System_Double_System_Int32_System_Threading_CancellationToken_"></a>

### ToBeCloseToAsync(double, int, CancellationToken)


```csharp
public Task ToBeCloseToAsync(double expected, int digits = 2, CancellationToken cancellationToken = default)
```


The matcher of the same name on `ValueExpectation<T>`: `toBeCloseTo`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |
| `digits` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PollExpectation_1_ToBeDefinedAsync_"></a>
<a id="E2E_PollExpectation_1_ToBeDefinedAsync_System_Threading_CancellationToken_"></a>

### ToBeDefinedAsync(CancellationToken)


```csharp
public Task ToBeDefinedAsync(CancellationToken cancellationToken = default)
```


The matcher of the same name on `ValueExpectation<T>`: `toBeDefined`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PollExpectation_1_ToBeFalsyAsync_"></a>
<a id="E2E_PollExpectation_1_ToBeFalsyAsync_System_Threading_CancellationToken_"></a>

### ToBeFalsyAsync(CancellationToken)


```csharp
public Task ToBeFalsyAsync(CancellationToken cancellationToken = default)
```


The matcher of the same name on `ValueExpectation<T>`: `toBeFalsy`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PollExpectation_1_ToBeGreaterThanAsync_"></a>
<a id="E2E_PollExpectation_1_ToBeGreaterThanAsync_System_Double_System_Threading_CancellationToken_"></a>

### ToBeGreaterThanAsync(double, CancellationToken)


```csharp
public Task ToBeGreaterThanAsync(double expected, CancellationToken cancellationToken = default)
```


The matcher of the same name on `ValueExpectation<T>`: `toBeGreaterThan`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PollExpectation_1_ToBeGreaterThanAsync_System_Numerics_BigInteger_System_Threading_CancellationToken_"></a>

### ToBeGreaterThanAsync(BigInteger, CancellationToken)


```csharp
public Task ToBeGreaterThanAsync(BigInteger expected, CancellationToken cancellationToken = default)
```


The matcher of the same name on `ValueExpectation<T>`: `toBeGreaterThan`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [BigInteger](https://learn.microsoft.com/dotnet/api/system.numerics.biginteger) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PollExpectation_1_ToBeGreaterThanOrEqualAsync_"></a>
<a id="E2E_PollExpectation_1_ToBeGreaterThanOrEqualAsync_System_Double_System_Threading_CancellationToken_"></a>

### ToBeGreaterThanOrEqualAsync(double, CancellationToken)


```csharp
public Task ToBeGreaterThanOrEqualAsync(double expected, CancellationToken cancellationToken = default)
```


The matcher of the same name on `ValueExpectation<T>`: `toBeGreaterThanOrEqual`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PollExpectation_1_ToBeGreaterThanOrEqualAsync_System_Numerics_BigInteger_System_Threading_CancellationToken_"></a>

### ToBeGreaterThanOrEqualAsync(BigInteger, CancellationToken)


```csharp
public Task ToBeGreaterThanOrEqualAsync(BigInteger expected, CancellationToken cancellationToken = default)
```


The matcher of the same name on `ValueExpectation<T>`: `toBeGreaterThanOrEqual`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [BigInteger](https://learn.microsoft.com/dotnet/api/system.numerics.biginteger) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PollExpectation_1_ToBeInstanceOfAsync_"></a>
<a id="E2E_PollExpectation_1_ToBeInstanceOfAsync_System_Type_System_Threading_CancellationToken_"></a>

### ToBeInstanceOfAsync(Type, CancellationToken)


```csharp
public Task ToBeInstanceOfAsync(Type expected, CancellationToken cancellationToken = default)
```


The matcher of the same name on `ValueExpectation<T>`: `toBeInstanceOf`.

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


The matcher of the same name on `ValueExpectation<T>`: `toBeInstanceOf`.

**Type parameters**

| Name | Description |
| --- | --- |
| `TClass` |  |

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PollExpectation_1_ToBeLessThanAsync_"></a>
<a id="E2E_PollExpectation_1_ToBeLessThanAsync_System_Double_System_Threading_CancellationToken_"></a>

### ToBeLessThanAsync(double, CancellationToken)


```csharp
public Task ToBeLessThanAsync(double expected, CancellationToken cancellationToken = default)
```


The matcher of the same name on `ValueExpectation<T>`: `toBeLessThan`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PollExpectation_1_ToBeLessThanAsync_System_Numerics_BigInteger_System_Threading_CancellationToken_"></a>

### ToBeLessThanAsync(BigInteger, CancellationToken)


```csharp
public Task ToBeLessThanAsync(BigInteger expected, CancellationToken cancellationToken = default)
```


The matcher of the same name on `ValueExpectation<T>`: `toBeLessThan`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [BigInteger](https://learn.microsoft.com/dotnet/api/system.numerics.biginteger) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PollExpectation_1_ToBeLessThanOrEqualAsync_"></a>
<a id="E2E_PollExpectation_1_ToBeLessThanOrEqualAsync_System_Double_System_Threading_CancellationToken_"></a>

### ToBeLessThanOrEqualAsync(double, CancellationToken)


```csharp
public Task ToBeLessThanOrEqualAsync(double expected, CancellationToken cancellationToken = default)
```


The matcher of the same name on `ValueExpectation<T>`: `toBeLessThanOrEqual`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PollExpectation_1_ToBeLessThanOrEqualAsync_System_Numerics_BigInteger_System_Threading_CancellationToken_"></a>

### ToBeLessThanOrEqualAsync(BigInteger, CancellationToken)


```csharp
public Task ToBeLessThanOrEqualAsync(BigInteger expected, CancellationToken cancellationToken = default)
```


The matcher of the same name on `ValueExpectation<T>`: `toBeLessThanOrEqual`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [BigInteger](https://learn.microsoft.com/dotnet/api/system.numerics.biginteger) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PollExpectation_1_ToBeNullAsync_"></a>
<a id="E2E_PollExpectation_1_ToBeNullAsync_System_Threading_CancellationToken_"></a>

### ToBeNullAsync(CancellationToken)


```csharp
public Task ToBeNullAsync(CancellationToken cancellationToken = default)
```


The matcher of the same name on `ValueExpectation<T>`: `toBeNull`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PollExpectation_1_ToBeOKAsync_"></a>
<a id="E2E_PollExpectation_1_ToBeOKAsync_System_Threading_CancellationToken_"></a>

### ToBeOKAsync(CancellationToken)


```csharp
public Task ToBeOKAsync(CancellationToken cancellationToken = default)
```


The matcher of the same name on `ValueExpectation<T>`: `toBeOK`, on a read that returns a [Response](/api/E2E/Response/) or a [WebResponse](/api/E2E/WebResponse/).

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PollExpectation_1_ToBeTruthyAsync_"></a>
<a id="E2E_PollExpectation_1_ToBeTruthyAsync_System_Threading_CancellationToken_"></a>

### ToBeTruthyAsync(CancellationToken)


```csharp
public Task ToBeTruthyAsync(CancellationToken cancellationToken = default)
```


The matcher of the same name on `ValueExpectation<T>`: `toBeTruthy`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PollExpectation_1_ToBeUndefinedAsync_"></a>
<a id="E2E_PollExpectation_1_ToBeUndefinedAsync_System_Threading_CancellationToken_"></a>

### ToBeUndefinedAsync(CancellationToken)


```csharp
public Task ToBeUndefinedAsync(CancellationToken cancellationToken = default)
```


The matcher of the same name on `ValueExpectation<T>`: `toBeUndefined`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PollExpectation_1_ToContainAsync_"></a>
<a id="E2E_PollExpectation_1_ToContainAsync_System_Object_System_Threading_CancellationToken_"></a>

### ToContainAsync(object?, CancellationToken)


```csharp
public Task ToContainAsync(object? expected, CancellationToken cancellationToken = default)
```


The matcher of the same name on `ValueExpectation<T>`: `toContain`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [object](https://learn.microsoft.com/dotnet/api/system.object) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PollExpectation_1_ToContainEqualAsync_"></a>
<a id="E2E_PollExpectation_1_ToContainEqualAsync_System_Object_System_Threading_CancellationToken_"></a>

### ToContainEqualAsync(object?, CancellationToken)


```csharp
public Task ToContainEqualAsync(object? expected, CancellationToken cancellationToken = default)
```


The matcher of the same name on `ValueExpectation<T>`: `toContainEqual`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [object](https://learn.microsoft.com/dotnet/api/system.object) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PollExpectation_1_ToEqualAsync_"></a>
<a id="E2E_PollExpectation_1_ToEqualAsync_System_Object_System_Threading_CancellationToken_"></a>

### ToEqualAsync(object?, CancellationToken)


```csharp
public Task ToEqualAsync(object? expected, CancellationToken cancellationToken = default)
```


The matcher of the same name on `ValueExpectation<T>`: `toEqual`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [object](https://learn.microsoft.com/dotnet/api/system.object) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PollExpectation_1_ToHaveLengthAsync_"></a>
<a id="E2E_PollExpectation_1_ToHaveLengthAsync_System_Int32_System_Threading_CancellationToken_"></a>

### ToHaveLengthAsync(int, CancellationToken)


```csharp
public Task ToHaveLengthAsync(int expected, CancellationToken cancellationToken = default)
```


The matcher of the same name on `ValueExpectation<T>`: `toHaveLength`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PollExpectation_1_ToHavePropertyAsync_"></a>
<a id="E2E_PollExpectation_1_ToHavePropertyAsync_System_Collections_Generic_IReadOnlyList_System_Object__System_Object_System_Threading_CancellationToken_"></a>

### `ToHavePropertyAsync(IReadOnlyList<object>, object?, CancellationToken)`


```csharp
public Task ToHavePropertyAsync(IReadOnlyList<object> path, object? expected, CancellationToken cancellationToken = default)
```


The matcher of the same name on `ValueExpectation<T>`: `toHaveProperty`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `path` | [IReadOnlyList&lt;object&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1) |  |
| `expected` | [object](https://learn.microsoft.com/dotnet/api/system.object) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PollExpectation_1_ToHavePropertyAsync_System_Collections_Generic_IReadOnlyList_System_Object__System_Threading_CancellationToken_"></a>

### `ToHavePropertyAsync(IReadOnlyList<object>, CancellationToken)`


```csharp
public Task ToHavePropertyAsync(IReadOnlyList<object> path, CancellationToken cancellationToken = default)
```


The matcher of the same name on `ValueExpectation<T>`: `toHaveProperty`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `path` | [IReadOnlyList&lt;object&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PollExpectation_1_ToHavePropertyAsync_System_String_System_Object_System_Threading_CancellationToken_"></a>

### ToHavePropertyAsync(string, object?, CancellationToken)


```csharp
public Task ToHavePropertyAsync(string path, object? expected, CancellationToken cancellationToken = default)
```


The matcher of the same name on `ValueExpectation<T>`: `toHaveProperty`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `path` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `expected` | [object](https://learn.microsoft.com/dotnet/api/system.object) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PollExpectation_1_ToHavePropertyAsync_System_String_System_Threading_CancellationToken_"></a>

### ToHavePropertyAsync(string, CancellationToken)


```csharp
public Task ToHavePropertyAsync(string path, CancellationToken cancellationToken = default)
```


The matcher of the same name on `ValueExpectation<T>`: `toHaveProperty`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `path` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PollExpectation_1_ToMatchAsync_"></a>
<a id="E2E_PollExpectation_1_ToMatchAsync_System_String_System_Threading_CancellationToken_"></a>

### ToMatchAsync(string, CancellationToken)


```csharp
public Task ToMatchAsync(string expected, CancellationToken cancellationToken = default)
```


The matcher of the same name on `ValueExpectation<T>`: `toMatch`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PollExpectation_1_ToMatchAsync_System_Text_RegularExpressions_Regex_System_Threading_CancellationToken_"></a>

### ToMatchAsync(Regex, CancellationToken)


```csharp
public Task ToMatchAsync(Regex expected, CancellationToken cancellationToken = default)
```


The matcher of the same name on `ValueExpectation<T>`: `toMatch`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [Regex](https://learn.microsoft.com/dotnet/api/system.text.regularexpressions.regex) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PollExpectation_1_ToMatchObjectAsync_"></a>
<a id="E2E_PollExpectation_1_ToMatchObjectAsync_System_Object_System_Threading_CancellationToken_"></a>

### ToMatchObjectAsync(object, CancellationToken)


```csharp
public Task ToMatchObjectAsync(object expected, CancellationToken cancellationToken = default)
```


The matcher of the same name on `ValueExpectation<T>`: `toMatchObject`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [object](https://learn.microsoft.com/dotnet/api/system.object) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_PollExpectation_1_ToMatchSchemaAsync_"></a>
<a id="E2E_PollExpectation_1_ToMatchSchemaAsync__1_E2E_StandardSchemaV1___0__System_Threading_CancellationToken_"></a>

### `ToMatchSchemaAsync<TOutput>(StandardSchemaV1<TOutput>, CancellationToken)`


```csharp
public Task<TOutput?> ToMatchSchemaAsync<TOutput>(StandardSchemaV1<TOutput> schema, CancellationToken cancellationToken = default)
```


The matcher of the same name on `ValueExpectation<T>`: `toMatchSchema`. Returns the schema's output of the read that held, or `null` when negated.

**Type parameters**

| Name | Description |
| --- | --- |
| `TOutput` |  |

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `schema` | `StandardSchemaV1<TOutput>` |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task&lt;TOutput&gt;](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task-1)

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


The matcher of the same name on `ValueExpectation<T>`: `toStrictEqual`.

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


The matcher of the same name on `ValueExpectation<T>`: `toThrow` with an asymmetric matcher.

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


The matcher of the same name on `ValueExpectation<T>`: `toThrow` with an exception.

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


The matcher of the same name on `ValueExpectation<T>`: `toThrow` with a message.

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


The matcher of the same name on `ValueExpectation<T>`: `toThrow` with a pattern.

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


The matcher of the same name on `ValueExpectation<T>`: `toThrow`, on a read that returns a delegate.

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


The matcher of the same name on `ValueExpectation<T>`: `toThrow` with an exception type.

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


The matcher of the same name on `ValueExpectation<T>`: `toThrow` with an exception type.

**Type parameters**

| Name | Description |
| --- | --- |
| `TException` |  |

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)
