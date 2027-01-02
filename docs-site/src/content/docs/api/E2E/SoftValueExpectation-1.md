---
title: "SoftValueExpectation<T>"
description: "The value matchers of ValueExpectation<T>, but an ASSERTION_FAILED is kept on the session instead of thrown, and the test body runs on. Any other error, such..."
editUrl: false
prev: false
next: false
sidebar:
  label: "SoftValueExpectation<T>"
  hidden: true
---

<a id="E2E_SoftValueExpectation_1"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed class SoftValueExpectation<T>
```


The value matchers of `ValueExpectation<T>`, but an `ASSERTION_FAILED` is kept on the session instead of thrown, and the
test body runs on. Any other error, such as `INVALID_ARGUMENT`, still throws.

**Type parameters**

| Name | Description |
| --- | --- |
| `T` |  |

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Expect/Soft.cs)

## Properties

<a id="E2E_SoftValueExpectation_1_Not_"></a>
<a id="E2E_SoftValueExpectation_1_Not"></a>

### Not


```csharp
public SoftValueExpectation<T> Not { get; }
```


Inverts the matcher, as `Not`. A failure is still kept, not thrown.

**Value:** [SoftValueExpectation&lt;T&gt;](./)

<a id="E2E_SoftValueExpectation_1_Rejects_"></a>
<a id="E2E_SoftValueExpectation_1_Rejects"></a>

### Rejects


```csharp
public PromisedValueExpectation Rejects { get; }
```


Softens `Rejects`: a failed matcher is kept and the task returned completes.

**Value:** [PromisedValueExpectation](/api/E2E/PromisedValueExpectation/)

<a id="E2E_SoftValueExpectation_1_Resolves_"></a>
<a id="E2E_SoftValueExpectation_1_Resolves"></a>

### Resolves


```csharp
public PromisedValueExpectation Resolves { get; }
```


Softens `Resolves`: a failed matcher is kept and the task returned completes.

**Value:** [PromisedValueExpectation](/api/E2E/PromisedValueExpectation/)

## Methods

<a id="E2E_SoftValueExpectation_1_ToBe_"></a>
<a id="E2E_SoftValueExpectation_1_ToBe__0_"></a>

### ToBe(T)


```csharp
public void ToBe(T expected)
```


The matcher of the same name on `ValueExpectation<T>`, with a failure kept.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | `T` |  |

<a id="E2E_SoftValueExpectation_1_ToBeCloseTo_"></a>
<a id="E2E_SoftValueExpectation_1_ToBeCloseTo_System_Double_System_Int32_"></a>

### ToBeCloseTo(double, int)


```csharp
public void ToBeCloseTo(double expected, int digits = 2)
```


The matcher of the same name on `ValueExpectation<T>`, with a failure kept.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |
| `digits` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |

<a id="E2E_SoftValueExpectation_1_ToBeDefined_"></a>
<a id="E2E_SoftValueExpectation_1_ToBeDefined"></a>

### ToBeDefined()


```csharp
public void ToBeDefined()
```


The matcher of the same name on `ValueExpectation<T>`, with a failure kept.

<a id="E2E_SoftValueExpectation_1_ToBeFalsy_"></a>
<a id="E2E_SoftValueExpectation_1_ToBeFalsy"></a>

### ToBeFalsy()


```csharp
public void ToBeFalsy()
```


The matcher of the same name on `ValueExpectation<T>`, with a failure kept.

<a id="E2E_SoftValueExpectation_1_ToBeGreaterThan_"></a>
<a id="E2E_SoftValueExpectation_1_ToBeGreaterThan_System_Double_"></a>

### ToBeGreaterThan(double)


```csharp
public void ToBeGreaterThan(double expected)
```


The matcher of the same name on `ValueExpectation<T>`, with a failure kept.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |

<a id="E2E_SoftValueExpectation_1_ToBeGreaterThan_System_Numerics_BigInteger_"></a>

### ToBeGreaterThan(BigInteger)


```csharp
public void ToBeGreaterThan(BigInteger expected)
```


The matcher of the same name on `ValueExpectation<T>`, with a failure kept.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [BigInteger](https://learn.microsoft.com/dotnet/api/system.numerics.biginteger) |  |

<a id="E2E_SoftValueExpectation_1_ToBeGreaterThanOrEqual_"></a>
<a id="E2E_SoftValueExpectation_1_ToBeGreaterThanOrEqual_System_Double_"></a>

### ToBeGreaterThanOrEqual(double)


```csharp
public void ToBeGreaterThanOrEqual(double expected)
```


The matcher of the same name on `ValueExpectation<T>`, with a failure kept.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |

<a id="E2E_SoftValueExpectation_1_ToBeGreaterThanOrEqual_System_Numerics_BigInteger_"></a>

### ToBeGreaterThanOrEqual(BigInteger)


```csharp
public void ToBeGreaterThanOrEqual(BigInteger expected)
```


The matcher of the same name on `ValueExpectation<T>`, with a failure kept.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [BigInteger](https://learn.microsoft.com/dotnet/api/system.numerics.biginteger) |  |

<a id="E2E_SoftValueExpectation_1_ToBeInstanceOf_"></a>
<a id="E2E_SoftValueExpectation_1_ToBeInstanceOf_System_Type_"></a>

### ToBeInstanceOf(Type)


```csharp
public void ToBeInstanceOf(Type expected)
```


The matcher of the same name on `ValueExpectation<T>`, with a failure kept.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [Type](https://learn.microsoft.com/dotnet/api/system.type) |  |

<a id="E2E_SoftValueExpectation_1_ToBeInstanceOf__1"></a>

### `ToBeInstanceOf<TClass>()`


```csharp
public void ToBeInstanceOf<TClass>()
```


The matcher of the same name on `ValueExpectation<T>`, with a failure kept.

**Type parameters**

| Name | Description |
| --- | --- |
| `TClass` |  |

<a id="E2E_SoftValueExpectation_1_ToBeLessThan_"></a>
<a id="E2E_SoftValueExpectation_1_ToBeLessThan_System_Double_"></a>

### ToBeLessThan(double)


```csharp
public void ToBeLessThan(double expected)
```


The matcher of the same name on `ValueExpectation<T>`, with a failure kept.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |

<a id="E2E_SoftValueExpectation_1_ToBeLessThan_System_Numerics_BigInteger_"></a>

### ToBeLessThan(BigInteger)


```csharp
public void ToBeLessThan(BigInteger expected)
```


The matcher of the same name on `ValueExpectation<T>`, with a failure kept.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [BigInteger](https://learn.microsoft.com/dotnet/api/system.numerics.biginteger) |  |

<a id="E2E_SoftValueExpectation_1_ToBeLessThanOrEqual_"></a>
<a id="E2E_SoftValueExpectation_1_ToBeLessThanOrEqual_System_Double_"></a>

### ToBeLessThanOrEqual(double)


```csharp
public void ToBeLessThanOrEqual(double expected)
```


The matcher of the same name on `ValueExpectation<T>`, with a failure kept.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |

<a id="E2E_SoftValueExpectation_1_ToBeLessThanOrEqual_System_Numerics_BigInteger_"></a>

### ToBeLessThanOrEqual(BigInteger)


```csharp
public void ToBeLessThanOrEqual(BigInteger expected)
```


The matcher of the same name on `ValueExpectation<T>`, with a failure kept.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [BigInteger](https://learn.microsoft.com/dotnet/api/system.numerics.biginteger) |  |

<a id="E2E_SoftValueExpectation_1_ToBeNull_"></a>
<a id="E2E_SoftValueExpectation_1_ToBeNull"></a>

### ToBeNull()


```csharp
public void ToBeNull()
```


The matcher of the same name on `ValueExpectation<T>`, with a failure kept.

<a id="E2E_SoftValueExpectation_1_ToBeOK_"></a>
<a id="E2E_SoftValueExpectation_1_ToBeOK"></a>

### ToBeOK()


```csharp
public void ToBeOK()
```


The matcher of the same name on `ValueExpectation<T>`, with a failure kept.

<a id="E2E_SoftValueExpectation_1_ToBeTruthy_"></a>
<a id="E2E_SoftValueExpectation_1_ToBeTruthy"></a>

### ToBeTruthy()


```csharp
public void ToBeTruthy()
```


The matcher of the same name on `ValueExpectation<T>`, with a failure kept.

<a id="E2E_SoftValueExpectation_1_ToBeUndefined_"></a>
<a id="E2E_SoftValueExpectation_1_ToBeUndefined"></a>

### ToBeUndefined()


```csharp
public void ToBeUndefined()
```


The matcher of the same name on `ValueExpectation<T>`, with a failure kept.

<a id="E2E_SoftValueExpectation_1_ToContain_"></a>
<a id="E2E_SoftValueExpectation_1_ToContain_System_Object_"></a>

### ToContain(object?)


```csharp
public void ToContain(object? expected)
```


The matcher of the same name on `ValueExpectation<T>`, with a failure kept.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [object](https://learn.microsoft.com/dotnet/api/system.object) |  |

<a id="E2E_SoftValueExpectation_1_ToContainEqual_"></a>
<a id="E2E_SoftValueExpectation_1_ToContainEqual_System_Object_"></a>

### ToContainEqual(object?)


```csharp
public void ToContainEqual(object? expected)
```


The matcher of the same name on `ValueExpectation<T>`, with a failure kept.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [object](https://learn.microsoft.com/dotnet/api/system.object) |  |

<a id="E2E_SoftValueExpectation_1_ToEqual_"></a>
<a id="E2E_SoftValueExpectation_1_ToEqual_System_Object_"></a>

### ToEqual(object?)


```csharp
public void ToEqual(object? expected)
```


The matcher of the same name on `ValueExpectation<T>`, with a failure kept.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [object](https://learn.microsoft.com/dotnet/api/system.object) |  |

<a id="E2E_SoftValueExpectation_1_ToHaveLength_"></a>
<a id="E2E_SoftValueExpectation_1_ToHaveLength_System_Int32_"></a>

### ToHaveLength(int)


```csharp
public void ToHaveLength(int expected)
```


The matcher of the same name on `ValueExpectation<T>`, with a failure kept.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |

<a id="E2E_SoftValueExpectation_1_ToHaveProperty_"></a>
<a id="E2E_SoftValueExpectation_1_ToHaveProperty_System_Collections_Generic_IReadOnlyList_System_Object__"></a>

### `ToHaveProperty(IReadOnlyList<object>)`


```csharp
public void ToHaveProperty(IReadOnlyList<object> path)
```


The matcher of the same name on `ValueExpectation<T>`, with a failure kept.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `path` | [IReadOnlyList&lt;object&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1) |  |

<a id="E2E_SoftValueExpectation_1_ToHaveProperty_System_Collections_Generic_IReadOnlyList_System_Object__System_Object_"></a>

### `ToHaveProperty(IReadOnlyList<object>, object?)`


```csharp
public void ToHaveProperty(IReadOnlyList<object> path, object? expected)
```


The matcher of the same name on `ValueExpectation<T>`, with a failure kept.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `path` | [IReadOnlyList&lt;object&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1) |  |
| `expected` | [object](https://learn.microsoft.com/dotnet/api/system.object) |  |

<a id="E2E_SoftValueExpectation_1_ToHaveProperty_System_String_"></a>

### ToHaveProperty(string)


```csharp
public void ToHaveProperty(string path)
```


The matcher of the same name on `ValueExpectation<T>`, with a failure kept.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `path` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

<a id="E2E_SoftValueExpectation_1_ToHaveProperty_System_String_System_Object_"></a>

### ToHaveProperty(string, object?)


```csharp
public void ToHaveProperty(string path, object? expected)
```


The matcher of the same name on `ValueExpectation<T>`, with a failure kept.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `path` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |
| `expected` | [object](https://learn.microsoft.com/dotnet/api/system.object) |  |

<a id="E2E_SoftValueExpectation_1_ToMatch_"></a>
<a id="E2E_SoftValueExpectation_1_ToMatch_System_String_"></a>

### ToMatch(string)


```csharp
public void ToMatch(string expected)
```


The matcher of the same name on `ValueExpectation<T>`, with a failure kept.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

<a id="E2E_SoftValueExpectation_1_ToMatch_System_Text_RegularExpressions_Regex_"></a>

### ToMatch(Regex)


```csharp
public void ToMatch(Regex expected)
```


The matcher of the same name on `ValueExpectation<T>`, with a failure kept.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [Regex](https://learn.microsoft.com/dotnet/api/system.text.regularexpressions.regex) |  |

<a id="E2E_SoftValueExpectation_1_ToMatchObject_"></a>
<a id="E2E_SoftValueExpectation_1_ToMatchObject_System_Object_"></a>

### ToMatchObject(object)


```csharp
public void ToMatchObject(object expected)
```


The matcher of the same name on `ValueExpectation<T>`, with a failure kept.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [object](https://learn.microsoft.com/dotnet/api/system.object) |  |

<a id="E2E_SoftValueExpectation_1_ToMatchSchema_"></a>
<a id="E2E_SoftValueExpectation_1_ToMatchSchema__1_E2E_StandardSchemaV1___0__"></a>

### `ToMatchSchema<TOutput>(StandardSchemaV1<TOutput>)`


```csharp
public TOutput? ToMatchSchema<TOutput>(StandardSchemaV1<TOutput> schema)
```


The matcher of the same name on `ValueExpectation<T>`, with a failure kept. It returns the schema's output when the value
matches, and `null` (the default) after a kept failure, as it does when negated.

**Type parameters**

| Name | Description |
| --- | --- |
| `TOutput` |  |

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `schema` | `StandardSchemaV1<TOutput>` |  |

**Returns:** `TOutput`

<a id="E2E_SoftValueExpectation_1_ToPassAsync_"></a>
<a id="E2E_SoftValueExpectation_1_ToPassAsync_E2E_PassOptions_System_Threading_CancellationToken_"></a>

### ToPassAsync(PassOptions?, CancellationToken)


```csharp
public Task ToPassAsync(PassOptions? options = null, CancellationToken cancellationToken = default)
```


The matcher of the same name on `ValueExpectation<T>`, with a failure kept.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `options` | [PassOptions](/api/E2E/PassOptions/) |  |
| `cancellationToken` | [CancellationToken](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) |  |

**Returns:** [Task](https://learn.microsoft.com/dotnet/api/system.threading.tasks.task)

<a id="E2E_SoftValueExpectation_1_ToStrictEqual_"></a>
<a id="E2E_SoftValueExpectation_1_ToStrictEqual_System_Object_"></a>

### ToStrictEqual(object?)


```csharp
public void ToStrictEqual(object? expected)
```


The matcher of the same name on `ValueExpectation<T>`, with a failure kept.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [object](https://learn.microsoft.com/dotnet/api/system.object) |  |

<a id="E2E_SoftValueExpectation_1_ToThrow_"></a>
<a id="E2E_SoftValueExpectation_1_ToThrow"></a>

### ToThrow()


```csharp
public void ToThrow()
```


The matcher of the same name on `ValueExpectation<T>`, with a failure kept.

<a id="E2E_SoftValueExpectation_1_ToThrow_E2E_AsymmetricMatcher_"></a>

### ToThrow(AsymmetricMatcher)


```csharp
public void ToThrow(AsymmetricMatcher expected)
```


The matcher of the same name on `ValueExpectation<T>`, with a failure kept.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [AsymmetricMatcher](/api/E2E/AsymmetricMatcher/) |  |

<a id="E2E_SoftValueExpectation_1_ToThrow_System_Exception_"></a>

### ToThrow(Exception)


```csharp
public void ToThrow(Exception expected)
```


The matcher of the same name on `ValueExpectation<T>`, with a failure kept.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [Exception](https://learn.microsoft.com/dotnet/api/system.exception) |  |

<a id="E2E_SoftValueExpectation_1_ToThrow_System_String_"></a>

### ToThrow(string)


```csharp
public void ToThrow(string expected)
```


The matcher of the same name on `ValueExpectation<T>`, with a failure kept.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

<a id="E2E_SoftValueExpectation_1_ToThrow_System_Text_RegularExpressions_Regex_"></a>

### ToThrow(Regex)


```csharp
public void ToThrow(Regex expected)
```


The matcher of the same name on `ValueExpectation<T>`, with a failure kept.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [Regex](https://learn.microsoft.com/dotnet/api/system.text.regularexpressions.regex) |  |

<a id="E2E_SoftValueExpectation_1_ToThrow_System_Type_"></a>

### ToThrow(Type)


```csharp
public void ToThrow(Type expected)
```


The matcher of the same name on `ValueExpectation<T>`, with a failure kept.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `expected` | [Type](https://learn.microsoft.com/dotnet/api/system.type) |  |

<a id="E2E_SoftValueExpectation_1_ToThrow__1"></a>

### `ToThrow<TException>()`


```csharp
public void ToThrow<TException>() where TException : Exception
```


The matcher of the same name on `ValueExpectation<T>`, with a failure kept.

**Type parameters**

| Name | Description |
| --- | --- |
| `TException` |  |
