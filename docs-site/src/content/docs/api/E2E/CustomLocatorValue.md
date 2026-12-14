---
title: "CustomLocatorValue"
description: "The payload of a custom locator node (upstream's CustomLocatorExpression.value, a JsonValue): JSON that core never reads. .NET-only wrapper: a JsonNode compa..."
editUrl: false
prev: false
next: false
sidebar:
  label: "CustomLocatorValue"
  hidden: true
---

<a id="E2E_CustomLocatorValue"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed class CustomLocatorValue : IEquatable<CustomLocatorValue>
```


The payload of a `custom` locator node (upstream's `CustomLocatorExpression.value`, a `JsonValue`): JSON that core never reads.
.NET-only wrapper: a [JsonNode](https://learn.microsoft.com/dotnet/api/system.text.json.nodes.jsonnode) compares by reference, and a [LocatorExpression](/api/E2E/LocatorExpression/) compares by value, so this compares
the JSON it holds.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEquatable&lt;CustomLocatorValue&gt;](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Locator/Screen.cs)

## Constructors

<a id="E2E_CustomLocatorValue__ctor_"></a>
<a id="E2E_CustomLocatorValue__ctor_System_Text_Json_Nodes_JsonNode_"></a>

### CustomLocatorValue(JsonNode?)


```csharp
public CustomLocatorValue(JsonNode? json)
```


**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `json` | [JsonNode](https://learn.microsoft.com/dotnet/api/system.text.json.nodes.jsonnode) |  |

## Properties

<a id="E2E_CustomLocatorValue_Json_"></a>
<a id="E2E_CustomLocatorValue_Json"></a>

### Json


```csharp
public JsonNode? Json { get; }
```


The JSON, or null for JSON `null`.

**Value:** [JsonNode](https://learn.microsoft.com/dotnet/api/system.text.json.nodes.jsonnode)

## Methods

<a id="E2E_CustomLocatorValue_AsString_"></a>
<a id="E2E_CustomLocatorValue_AsString"></a>

### AsString()


```csharp
public string? AsString()
```


The value when it is a JSON string, else null.

**Returns:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_CustomLocatorValue_Equals_"></a>
<a id="E2E_CustomLocatorValue_Equals_E2E_CustomLocatorValue_"></a>

### Equals(CustomLocatorValue?)


```csharp
public bool Equals(CustomLocatorValue? other)
```


Indicates whether the current object is equal to another object of the same type.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `other` | [CustomLocatorValue](./) | An object to compare with this object. |

**Returns:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean) — &lt;a href="https://learn.microsoft.com/dotnet/csharp/language-reference/builtin-types/bool"&gt;true&lt;/a&gt; if the current object is equal to the `other` parameter; otherwise, &lt;a href="https://learn.microsoft.com/dotnet/csharp/language-reference/builtin-types/bool"&gt;false&lt;/a&gt;.

<a id="E2E_CustomLocatorValue_Equals_System_Object_"></a>

### Equals(object?)


```csharp
public override bool Equals(object? obj)
```


Determines whether the specified object is equal to the current object.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `obj` | [object](https://learn.microsoft.com/dotnet/api/system.object) | The object to compare with the current object. |

**Returns:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean) — &lt;a href="https://learn.microsoft.com/dotnet/csharp/language-reference/builtin-types/bool"&gt;true&lt;/a&gt; if the specified object  is equal to the current object; otherwise, &lt;a href="https://learn.microsoft.com/dotnet/csharp/language-reference/builtin-types/bool"&gt;false&lt;/a&gt;.

<a id="E2E_CustomLocatorValue_GetHashCode_"></a>
<a id="E2E_CustomLocatorValue_GetHashCode"></a>

### GetHashCode()


```csharp
public override int GetHashCode()
```


Serves as the default hash function.

**Returns:** [int](https://learn.microsoft.com/dotnet/api/system.int32) — A hash code for the current object.

## Operators

<a id="E2E_CustomLocatorValue_op_Implicit_"></a>
<a id="E2E_CustomLocatorValue_op_Implicit_System_String__E2E_CustomLocatorValue"></a>

### implicit operator CustomLocatorValue(string)


```csharp
public static implicit operator CustomLocatorValue(string value)
```


**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `value` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [CustomLocatorValue](./)
