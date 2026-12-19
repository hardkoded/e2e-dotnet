---
title: "RequestHeaderValue"
description: "One request header value (upstream's RequestHeaderValue, core/types.ts). Values become strings at runtime, as Fetch converts them, including null and the def..."
editUrl: false
prev: false
next: false
sidebar:
  label: "RequestHeaderValue"
  hidden: true
---

<a id="E2E_RequestHeaderValue"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public readonly record struct RequestHeaderValue : IEquatable<RequestHeaderValue>
```


One request header value (upstream's `RequestHeaderValue`, `core/types.ts`). Values become strings at runtime, as Fetch converts
them, including null and the default value (`default(RequestHeaderValue)`), which send `null` and `undefined`.
A header value is not nullable: null does not compile.

**Implements:** [IEquatable&lt;RequestHeaderValue&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Run/Request.cs)

## Constructors

<a id="E2E_RequestHeaderValue__ctor_"></a>
<a id="E2E_RequestHeaderValue__ctor_System_String_"></a>

### RequestHeaderValue(string)


```csharp
public RequestHeaderValue(string value)
```


Makes a header value from `value`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `value` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

## Methods

<a id="E2E_RequestHeaderValue_ToString_"></a>
<a id="E2E_RequestHeaderValue_ToString"></a>

### ToString()


```csharp
public override string ToString()
```


The text sent: `null` for a null string, or `undefined` for the default value.

**Returns:** [string](https://learn.microsoft.com/dotnet/api/system.string)

## Operators

<a id="E2E_RequestHeaderValue_op_Implicit_"></a>
<a id="E2E_RequestHeaderValue_op_Implicit_System_Boolean__E2E_RequestHeaderValue"></a>

### implicit operator RequestHeaderValue(bool)


```csharp
public static implicit operator RequestHeaderValue(bool value)
```


Converts a boolean header value as `true` or `false`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `value` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) |  |

**Returns:** [RequestHeaderValue](./)

<a id="E2E_RequestHeaderValue_op_Implicit_System_Int32__E2E_RequestHeaderValue"></a>

### implicit operator RequestHeaderValue(int)


```csharp
public static implicit operator RequestHeaderValue(int value)
```


Converts a number header value as an invariant integer.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `value` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |

**Returns:** [RequestHeaderValue](./)

<a id="E2E_RequestHeaderValue_op_Implicit_System_Int64__E2E_RequestHeaderValue"></a>

### implicit operator RequestHeaderValue(long)


```csharp
public static implicit operator RequestHeaderValue(long value)
```


Converts a number header value as an invariant integer.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `value` | [long](https://learn.microsoft.com/dotnet/api/system.int64) |  |

**Returns:** [RequestHeaderValue](./)

<a id="E2E_RequestHeaderValue_op_Implicit_System_String__E2E_RequestHeaderValue"></a>

### implicit operator RequestHeaderValue(string)


```csharp
public static implicit operator RequestHeaderValue(string value)
```


Converts a string header value.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `value` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [RequestHeaderValue](./)
