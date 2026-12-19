---
title: "RequestParamValue"
description: "One query parameter value of Params: a string, a finite number, or a boolean (upstream's param value of params, core/types.ts)."
editUrl: false
prev: false
next: false
sidebar:
  label: "RequestParamValue"
  hidden: true
---

<a id="E2E_RequestParamValue"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public readonly record struct RequestParamValue : IEquatable<RequestParamValue>
```


One query parameter value of [Params](/api/E2E/APIRequestOptions/#E2E_APIRequestOptions_Params): a string, a finite number, or a boolean (upstream's param value
of `params`, `core/types.ts`).

**Implements:** [IEquatable&lt;RequestParamValue&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Run/Request.cs)

## Constructors

<a id="E2E_RequestParamValue__ctor_"></a>
<a id="E2E_RequestParamValue__ctor_System_String_"></a>

### RequestParamValue(string)


```csharp
public RequestParamValue(string value)
```


Makes a parameter value from `value`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `value` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

## Operators

<a id="E2E_RequestParamValue_op_Implicit_"></a>
<a id="E2E_RequestParamValue_op_Implicit_System_Boolean__E2E_RequestParamValue"></a>

### implicit operator RequestParamValue(bool)


```csharp
public static implicit operator RequestParamValue(bool value)
```


Converts a boolean parameter value.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `value` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) |  |

**Returns:** [RequestParamValue](./)

<a id="E2E_RequestParamValue_op_Implicit_System_Decimal__E2E_RequestParamValue"></a>

### implicit operator RequestParamValue(decimal)


```csharp
public static implicit operator RequestParamValue(decimal value)
```


Converts a number parameter value.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `value` | [decimal](https://learn.microsoft.com/dotnet/api/system.decimal) |  |

**Returns:** [RequestParamValue](./)

<a id="E2E_RequestParamValue_op_Implicit_System_Double__E2E_RequestParamValue"></a>

### implicit operator RequestParamValue(double)


```csharp
public static implicit operator RequestParamValue(double value)
```


Converts a number parameter value.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `value` | [double](https://learn.microsoft.com/dotnet/api/system.double) |  |

**Returns:** [RequestParamValue](./)

<a id="E2E_RequestParamValue_op_Implicit_System_Int32__E2E_RequestParamValue"></a>

### implicit operator RequestParamValue(int)


```csharp
public static implicit operator RequestParamValue(int value)
```


Converts a number parameter value.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `value` | [int](https://learn.microsoft.com/dotnet/api/system.int32) |  |

**Returns:** [RequestParamValue](./)

<a id="E2E_RequestParamValue_op_Implicit_System_Int64__E2E_RequestParamValue"></a>

### implicit operator RequestParamValue(long)


```csharp
public static implicit operator RequestParamValue(long value)
```


Converts a number parameter value.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `value` | [long](https://learn.microsoft.com/dotnet/api/system.int64) |  |

**Returns:** [RequestParamValue](./)

<a id="E2E_RequestParamValue_op_Implicit_System_Single__E2E_RequestParamValue"></a>

### implicit operator RequestParamValue(float)


```csharp
public static implicit operator RequestParamValue(float value)
```


Converts a number parameter value.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `value` | [float](https://learn.microsoft.com/dotnet/api/system.single) |  |

**Returns:** [RequestParamValue](./)

<a id="E2E_RequestParamValue_op_Implicit_System_String__E2E_RequestParamValue"></a>

### implicit operator RequestParamValue(string)


```csharp
public static implicit operator RequestParamValue(string value)
```


Converts a string parameter value.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `value` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [RequestParamValue](./)
