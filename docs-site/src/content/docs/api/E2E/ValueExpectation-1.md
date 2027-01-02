---
title: "ValueExpectation<T>"
description: "Synchronous matchers over a plain value, from That<T>. A failure is an ASSERTION_FAILED TestException. The optional message of the call opens every failure,..."
editUrl: false
prev: false
next: false
sidebar:
  label: "ValueExpectation<T>"
  hidden: true
---

<a id="E2E_ValueExpectation_1"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed class ValueExpectation<T>
```


Synchronous matchers over a plain value, from `That<T>`. A failure is an `ASSERTION_FAILED`
[TestException](/api/E2E/TestException/). The optional message of the call opens every failure, and survives `Not`.

**Type parameters**

| Name | Description |
| --- | --- |
| `T` |  |

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

.NET has no `undefined`: [Undefined](/api/E2E/Expect/#E2E_Expect_Undefined) stands for it, and `null` is only `null`. Values compare by structure whatever
their class: see `ToEqual`. There is no Standard Schema in .NET: `ToMatchSchema<T>` takes a
`StandardSchemaV1<T>` instead, a delegate that any schema library can be adapted to.

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Expect/Values.cs)

## Properties

<a id="E2E_ValueExpectation_1_Not_"></a>
<a id="E2E_ValueExpectation_1_Not"></a>

### Not


```csharp
public ValueExpectation<T> Not { get; }
```


Inverts the matcher.

**Value:** [ValueExpectation&lt;T&gt;](./)

<a id="E2E_ValueExpectation_1_Rejects_"></a>
<a id="E2E_ValueExpectation_1_Rejects"></a>

### Rejects


```csharp
public PromisedValueExpectation Rejects { get; }
```


Runs every value matcher on the exception the [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task) passed to `Expect.That` rejects with. A task that resolves fails
the assertion.

**Value:** [PromisedValueExpectation](/api/E2E/PromisedValueExpectation/)

<a id="E2E_ValueExpectation_1_Resolves_"></a>
<a id="E2E_ValueExpectation_1_Resolves"></a>

### Resolves


```csharp
public PromisedValueExpectation Resolves { get; }
```


Runs every value matcher on what the [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task) passed to `Expect.That` resolves with. A task that rejects fails the
assertion. A non-generic [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task) resolves with [Undefined](/api/E2E/Expect/#E2E_Expect_Undefined).

**Value:** [PromisedValueExpectation](/api/E2E/PromisedValueExpectation/)

## Methods

<a id="E2E_ValueExpectation_1_ToBe_"></a>
<a id="E2E_ValueExpectation_1_ToBe__0_"></a>

### ToBe(T)


```csharp
public void ToBe(T expected)
```


Compares with JavaScript's `Object.is`: a number equals itself (`NaN` included), `0` is not `-0`, and an object must be the same instance.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | `T` |  |

<a id="E2E_ValueExpectation_1_ToBeCloseTo_"></a>
<a id="E2E_ValueExpectation_1_ToBeCloseTo_System_Double_System_Int32_"></a>

### ToBeCloseTo(double, int)


```csharp
public void ToBeCloseTo(double expected, int digits = 2)
```


Jest's rule: the difference must be under half a unit of the last kept digit, `10 ** -digits / 2`, so `ToBeCloseTo(60)`
accepts 59.996 and rejects 59.99. Infinite values pass only when they are the same infinity.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |
| `digits` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |

<a id="E2E_ValueExpectation_1_ToBeDefined_"></a>
<a id="E2E_ValueExpectation_1_ToBeDefined"></a>

### ToBeDefined()


```csharp
public void ToBeDefined()
```


Requires any value but [Undefined](/api/E2E/Expect/#E2E_Expect_Undefined): `null` is defined.

<a id="E2E_ValueExpectation_1_ToBeFalsy_"></a>
<a id="E2E_ValueExpectation_1_ToBeFalsy"></a>

### ToBeFalsy()


```csharp
public void ToBeFalsy()
```


Requires a falsy value.

<a id="E2E_ValueExpectation_1_ToBeGreaterThan_"></a>
<a id="E2E_ValueExpectation_1_ToBeGreaterThan_System_Double_"></a>

### ToBeGreaterThan(double)


```csharp
public void ToBeGreaterThan(double expected)
```


Requires a numeric lower bound.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |

<a id="E2E_ValueExpectation_1_ToBeGreaterThan_System_Numerics_BigInteger_"></a>

### ToBeGreaterThan(BigInteger)


```csharp
public void ToBeGreaterThan(BigInteger expected)
```


Requires a numeric lower bound, as a [BigInteger](https://learn.microsoft.com/dotnet/api/system.numerics.biginteger) compared exactly.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [BigInteger](https://learn.microsoft.com/dotnet/api/system.numerics.biginteger) |  |

<a id="E2E_ValueExpectation_1_ToBeGreaterThanOrEqual_"></a>
<a id="E2E_ValueExpectation_1_ToBeGreaterThanOrEqual_System_Double_"></a>

### ToBeGreaterThanOrEqual(double)


```csharp
public void ToBeGreaterThanOrEqual(double expected)
```


Requires a numeric lower bound, inclusive.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |

<a id="E2E_ValueExpectation_1_ToBeGreaterThanOrEqual_System_Numerics_BigInteger_"></a>

### ToBeGreaterThanOrEqual(BigInteger)


```csharp
public void ToBeGreaterThanOrEqual(BigInteger expected)
```


Requires a numeric lower bound, inclusive, as a [BigInteger](https://learn.microsoft.com/dotnet/api/system.numerics.biginteger) compared exactly.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [BigInteger](https://learn.microsoft.com/dotnet/api/system.numerics.biginteger) |  |

<a id="E2E_ValueExpectation_1_ToBeInstanceOf_"></a>
<a id="E2E_ValueExpectation_1_ToBeInstanceOf_System_Type_"></a>

### ToBeInstanceOf(Type)


```csharp
public void ToBeInstanceOf(Type expected)
```


Requires the value to be an instance of `expected`, subclasses and implementations included.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [Type](https://learn.microsoft.com/dotnet/api/system.type) |  |

<a id="E2E_ValueExpectation_1_ToBeInstanceOf__1"></a>

### `ToBeInstanceOf<TClass>()`


```csharp
public void ToBeInstanceOf<TClass>()
```


Requires the value to be an instance of `expected`, subclasses and implementations included.

**Type parameters**

| Name | Description |
| --- | --- |
| `TClass` |  |

<a id="E2E_ValueExpectation_1_ToBeLessThan_"></a>
<a id="E2E_ValueExpectation_1_ToBeLessThan_System_Double_"></a>

### ToBeLessThan(double)


```csharp
public void ToBeLessThan(double expected)
```


Requires a numeric upper bound.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |

<a id="E2E_ValueExpectation_1_ToBeLessThan_System_Numerics_BigInteger_"></a>

### ToBeLessThan(BigInteger)


```csharp
public void ToBeLessThan(BigInteger expected)
```


Requires a numeric upper bound, as a [BigInteger](https://learn.microsoft.com/dotnet/api/system.numerics.biginteger) compared exactly.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [BigInteger](https://learn.microsoft.com/dotnet/api/system.numerics.biginteger) |  |

<a id="E2E_ValueExpectation_1_ToBeLessThanOrEqual_"></a>
<a id="E2E_ValueExpectation_1_ToBeLessThanOrEqual_System_Double_"></a>

### ToBeLessThanOrEqual(double)


```csharp
public void ToBeLessThanOrEqual(double expected)
```


Requires a numeric upper bound, inclusive.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |

<a id="E2E_ValueExpectation_1_ToBeLessThanOrEqual_System_Numerics_BigInteger_"></a>

### ToBeLessThanOrEqual(BigInteger)


```csharp
public void ToBeLessThanOrEqual(BigInteger expected)
```


Requires a numeric upper bound, inclusive, as a [BigInteger](https://learn.microsoft.com/dotnet/api/system.numerics.biginteger) compared exactly.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [BigInteger](https://learn.microsoft.com/dotnet/api/system.numerics.biginteger) |  |

<a id="E2E_ValueExpectation_1_ToBeNull_"></a>
<a id="E2E_ValueExpectation_1_ToBeNull"></a>

### ToBeNull()


```csharp
public void ToBeNull()
```


Requires `null`.

<a id="E2E_ValueExpectation_1_ToBeOK_"></a>
<a id="E2E_ValueExpectation_1_ToBeOK"></a>

### ToBeOK()


```csharp
public void ToBeOK()
```


Requires a response whose status is 2xx (200 to 299): the [Response](/api/E2E/Response/) `request` returns, or the [WebResponse](/api/E2E/WebResponse/)
`WaitForResponseAsync` and a route's `FetchAsync` return. The failure names the status and the URL's origin and path; the body
is never read. A value that is neither fails with `toBeOK requires a response`, negated too, and its text is never printed.

<a id="E2E_ValueExpectation_1_ToBeTruthy_"></a>
<a id="E2E_ValueExpectation_1_ToBeTruthy"></a>

### ToBeTruthy()


```csharp
public void ToBeTruthy()
```


Requires a truthy value: not `null`, [Undefined](/api/E2E/Expect/#E2E_Expect_Undefined), `false`, `0`, `NaN`, or an empty string.

<a id="E2E_ValueExpectation_1_ToBeUndefined_"></a>
<a id="E2E_ValueExpectation_1_ToBeUndefined"></a>

### ToBeUndefined()


```csharp
public void ToBeUndefined()
```


Requires [Undefined](/api/E2E/Expect/#E2E_Expect_Undefined): `null` is not `undefined`.

<a id="E2E_ValueExpectation_1_ToContain_"></a>
<a id="E2E_ValueExpectation_1_ToContain_System_Object_"></a>

### ToContain(object?)


```csharp
public void ToContain(object? expected)
```


Requires string or collection containment. A collection is searched with `ToEqual` rules.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [object](https://learn.microsoft.com/dotnet/api/system.object) |  |

<a id="E2E_ValueExpectation_1_ToContainEqual_"></a>
<a id="E2E_ValueExpectation_1_ToContainEqual_System_Object_"></a>

### ToContainEqual(object?)


```csharp
public void ToContainEqual(object? expected)
```


Requires a collection with an item equal to `expected` by `ToEqual` rules. It stops at the first match.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [object](https://learn.microsoft.com/dotnet/api/system.object) |  |

<a id="E2E_ValueExpectation_1_ToEqual_"></a>
<a id="E2E_ValueExpectation_1_ToEqual_System_Object_"></a>

### ToEqual(object?)


```csharp
public void ToEqual(object? expected)
```


Performs recursive structural equality. A class is not compared: a record equals a dictionary of its property names, and a map
([IDictionary](https://learn.microsoft.com/dotnet/api/system.collections.idictionary)), a set (`ISet<T>`), and an array each match by its own rule. Takes [Any(Type)](/api/E2E/Expect/#E2E_Expect_Any_System_Type_) and the
other asymmetric matchers anywhere in `expected`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [object](https://learn.microsoft.com/dotnet/api/system.object) |  |

<a id="E2E_ValueExpectation_1_ToHaveLength_"></a>
<a id="E2E_ValueExpectation_1_ToHaveLength_System_Int32_"></a>

### ToHaveLength(int)


```csharp
public void ToHaveLength(int expected)
```


Requires a `length` equal to `expected`: a string, an array, a collection, or anything with a numeric `Length` or `Count`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |

**Exceptions**

| Type | Condition |
| --- | --- |
| [TestException](/api/E2E/TestException/) | `INVALID_ARGUMENT` when `expected` is negative, negated too. |

<a id="E2E_ValueExpectation_1_ToHaveProperty_"></a>
<a id="E2E_ValueExpectation_1_ToHaveProperty_System_Collections_Generic_IReadOnlyList_System_Object__"></a>

### `ToHaveProperty(IReadOnlyList<object>)`


```csharp
public void ToHaveProperty(IReadOnlyList<object> path)
```


Requires the property at `path`, one key per element, to exist. An element may be an empty key.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `path` | [IReadOnlyList&lt;object&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1) |  |

<a id="E2E_ValueExpectation_1_ToHaveProperty_System_Collections_Generic_IReadOnlyList_System_Object__System_Object_"></a>

### `ToHaveProperty(IReadOnlyList<object>, object?)`


```csharp
public void ToHaveProperty(IReadOnlyList<object> path, object? expected)
```


Requires the property at `path`, one key per element, to equal `expected` by `ToEqual` rules.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `path` | [IReadOnlyList&lt;object&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1) |  |
| `expected` | [object](https://learn.microsoft.com/dotnet/api/system.object) |  |

<a id="E2E_ValueExpectation_1_ToHaveProperty_System_String_"></a>

### ToHaveProperty(string)


```csharp
public void ToHaveProperty(string path)
```


Requires the property at the dotted `path` to exist. A key that holds a dot needs the list form; the list form also accepts an empty key.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `path` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

<a id="E2E_ValueExpectation_1_ToHaveProperty_System_String_System_Object_"></a>

### ToHaveProperty(string, object?)


```csharp
public void ToHaveProperty(string path, object? expected)
```


Requires the property at the dotted `path` to equal `expected` by `ToEqual` rules.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `path` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `expected` | [object](https://learn.microsoft.com/dotnet/api/system.object) |  |

<a id="E2E_ValueExpectation_1_ToMatch_"></a>
<a id="E2E_ValueExpectation_1_ToMatch_System_String_"></a>

### ToMatch(string)


```csharp
public void ToMatch(string expected)
```


Requires the string to contain `expected`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

<a id="E2E_ValueExpectation_1_ToMatch_System_Text_RegularExpressions_Regex_"></a>

### ToMatch(Regex)


```csharp
public void ToMatch(Regex expected)
```


Requires the string to match `expected`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [Regex](https://learn.microsoft.com/dotnet/api/system.text.regularexpressions.regex) |  |

<a id="E2E_ValueExpectation_1_ToMatchObject_"></a>
<a id="E2E_ValueExpectation_1_ToMatchObject_System_Object_"></a>

### ToMatchObject(object)


```csharp
public void ToMatchObject(object expected)
```


Requires every property of `expected` to match recursively; extra properties on the value are fine, arrays must match element-wise with equal length.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [object](https://learn.microsoft.com/dotnet/api/system.object) |  |

<a id="E2E_ValueExpectation_1_ToMatchSchema_"></a>
<a id="E2E_ValueExpectation_1_ToMatchSchema__1_E2E_StandardSchemaV1___0__"></a>

### `ToMatchSchema<TOutput>(StandardSchemaV1<TOutput>)`


```csharp
public TOutput? ToMatchSchema<TOutput>(StandardSchemaV1<TOutput> schema)
```


Validates the value with `schema`, synchronously. Returns the schema's output (defaults applied, transforms run). A
failure lists every issue, one line each, by its path. A negated check returns `null` (the default) instead of an output.

**Type parameters**

| Name | Description |
| --- | --- |
| `TOutput` |  |

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `schema` | `StandardSchemaV1<TOutput>` |  |

**Returns:** `TOutput`

**Exceptions**

| Type | Condition |
| --- | --- |
| [TestException](/api/E2E/TestException/) | `INVALID_ARGUMENT` when `schema` is `null`. |

<a id="E2E_ValueExpectation_1_ToPassAsync_"></a>
<a id="E2E_ValueExpectation_1_ToPassAsync_E2E_PassOptions_System_Threading_CancellationToken_"></a>

### ToPassAsync(PassOptions?, CancellationToken)


```csharp
public Task ToPassAsync(PassOptions? options = null, CancellationToken cancellationToken = default)
```


Retries the block passed to `Expect.That` (an [Action](https://learn.microsoft.com/dotnet/api/system.action), a `Func<Task>`, or a
`Func<CancellationToken, Task>`) until it runs without throwing or the deadline passes. Negated, it passes on the first try that
throws and fails when the block keeps passing. Anything else is `INVALID_ARGUMENT`. The timeout and the pauses default to the
`toPass` config key. A try that is still running when it fails or is cut at the deadline gets its token cancelled.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [PassOptions](/api/E2E/PassOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_ValueExpectation_1_ToStrictEqual_"></a>
<a id="E2E_ValueExpectation_1_ToStrictEqual_System_Object_"></a>

### ToStrictEqual(object?)


```csharp
public void ToStrictEqual(object? expected)
```


Jest's `toStrictEqual`: `ToEqual` that also compares the class of every object (an anonymous type and a dictionary are the plain object),
and counts a member that holds [Undefined](/api/E2E/Expect/#E2E_Expect_Undefined) as different from a missing one.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [object](https://learn.microsoft.com/dotnet/api/system.object) |  |

<a id="E2E_ValueExpectation_1_ToThrow_"></a>
<a id="E2E_ValueExpectation_1_ToThrow"></a>

### ToThrow()


```csharp
public void ToThrow()
```


Calls the function (an [Action](https://learn.microsoft.com/dotnet/api/system.action) or a `Func<T>`) and requires it to throw anything.

<a id="E2E_ValueExpectation_1_ToThrow_E2E_AsymmetricMatcher_"></a>

### ToThrow(AsymmetricMatcher)


```csharp
public void ToThrow(AsymmetricMatcher expected)
```


Calls the function and requires the thrown value to satisfy the asymmetric matcher `expected`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [AsymmetricMatcher](/api/E2E/AsymmetricMatcher/) |  |

<a id="E2E_ValueExpectation_1_ToThrow_System_Exception_"></a>

### ToThrow(Exception)


```csharp
public void ToThrow(Exception expected)
```


Calls the function and requires it to throw an exception with the message of `expected` and the same [InnerException](https://learn.microsoft.com/dotnet/api/system.exception.innerexception) chain, whatever its class.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [Exception](https://learn.microsoft.com/dotnet/api/system.exception) |  |

<a id="E2E_ValueExpectation_1_ToThrow_System_String_"></a>

### ToThrow(string)


```csharp
public void ToThrow(string expected)
```


Calls the function and requires it to throw an exception whose message contains `expected`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

<a id="E2E_ValueExpectation_1_ToThrow_System_Text_RegularExpressions_Regex_"></a>

### ToThrow(Regex)


```csharp
public void ToThrow(Regex expected)
```


Calls the function and requires it to throw an exception whose message matches `expected`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [Regex](https://learn.microsoft.com/dotnet/api/system.text.regularexpressions.regex) |  |

<a id="E2E_ValueExpectation_1_ToThrow_System_Type_"></a>

### ToThrow(Type)


```csharp
public void ToThrow(Type expected)
```


Calls the function and requires it to throw an instance of `expected`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [Type](https://learn.microsoft.com/dotnet/api/system.type) |  |

<a id="E2E_ValueExpectation_1_ToThrow__1"></a>

### `ToThrow<TException>()`


```csharp
public void ToThrow<TException>() where TException : Exception
```


Calls the function and requires it to throw an instance of `expected`.

**Type parameters**

| Name | Description |
| --- | --- |
| `TException` |  |
