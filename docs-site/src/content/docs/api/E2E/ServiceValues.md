---
title: "ServiceValues"
description: "The values the configured services yielded, keyed by name (upstream's ServiceValues, types/services.ts): what the services fixture holds and what an app.comm..."
editUrl: false
prev: false
next: false
sidebar:
  label: "ServiceValues"
  hidden: true
---

<a id="E2E_ServiceValues"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed class ServiceValues : IReadOnlyDictionary<string, object>, IReadOnlyCollection<KeyValuePair<string, object>>, IEnumerable<KeyValuePair<string, object>>, IEnumerable
```


The values the configured services yielded, keyed by name (upstream's `ServiceValues`, `types/services.ts`): what the
`services` fixture holds and what an `app.command.env` function receives. A service the config sets to nothing has no entry.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IReadOnlyDictionary&lt;string, object&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlydictionary-2), [IReadOnlyCollection&lt;KeyValuePair&lt;string, object&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlycollection-1), [IEnumerable&lt;KeyValuePair&lt;string, object&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ienumerable-1), [IEnumerable](https://learn.microsoft.com/dotnet/api/system.collections.ienumerable)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Config/Service.cs)

## Properties

<a id="E2E_ServiceValues_Count_"></a>
<a id="E2E_ServiceValues_Count"></a>

### Count


```csharp
public int Count { get; }
```


Gets the number of elements in the collection.

**Value:** [int](https://learn.microsoft.com/dotnet/api/system.int32) — The number of elements in the collection.

<a id="E2E_ServiceValues_Empty_"></a>
<a id="E2E_ServiceValues_Empty"></a>

### Empty


```csharp
public static ServiceValues Empty { get; }
```


No services.

**Value:** [ServiceValues](./)

<a id="E2E_ServiceValues_Item_"></a>
<a id="E2E_ServiceValues_Item_System_String_"></a>

### this[string]


```csharp
public object this[string key] { get; }
```


Gets the element that has the specified key in the read-only dictionary.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `key` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The key to locate. |

**Value:** [object](https://learn.microsoft.com/dotnet/api/system.object) — The element that has the specified key in the read-only dictionary.

**Exceptions**

| Type | Condition |
| --- | --- |
| [ArgumentNullException](https://learn.microsoft.com/dotnet/api/system.argumentnullexception) | &lt;code class="paramref"&gt;key&lt;/code&gt; is &lt;a href="https://learn.microsoft.com/dotnet/csharp/language-reference/keywords/null"&gt;null&lt;/a&gt;. |
| [KeyNotFoundException](https://learn.microsoft.com/dotnet/api/system.collections.generic.keynotfoundexception) | The property is retrieved and &lt;code class="paramref"&gt;key&lt;/code&gt; is not found. |

<a id="E2E_ServiceValues_Keys_"></a>
<a id="E2E_ServiceValues_Keys"></a>

### Keys


```csharp
public IEnumerable<string> Keys { get; }
```


Gets an enumerable collection that contains the keys in the read-only dictionary.

**Value:** [IEnumerable&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ienumerable-1) — An enumerable collection that contains the keys in the read-only dictionary.

<a id="E2E_ServiceValues_Values_"></a>
<a id="E2E_ServiceValues_Values"></a>

### Values


```csharp
public IEnumerable<object> Values { get; }
```


Gets an enumerable collection that contains the values in the read-only dictionary.

**Value:** [IEnumerable&lt;object&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ienumerable-1) — An enumerable collection that contains the values in the read-only dictionary.

## Methods

<a id="E2E_ServiceValues_ContainsKey_"></a>
<a id="E2E_ServiceValues_ContainsKey_System_String_"></a>

### ContainsKey(string)


```csharp
public bool ContainsKey(string key)
```


Determines whether the read-only dictionary contains an element that has the specified key.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `key` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The key to locate. |

**Returns:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean) — &lt;a href="https://learn.microsoft.com/dotnet/csharp/language-reference/builtin-types/bool"&gt;true&lt;/a&gt; if the read-only dictionary contains an element that has the specified key; otherwise, &lt;a href="https://learn.microsoft.com/dotnet/csharp/language-reference/builtin-types/bool"&gt;false&lt;/a&gt;.

**Exceptions**

| Type | Condition |
| --- | --- |
| [ArgumentNullException](https://learn.microsoft.com/dotnet/api/system.argumentnullexception) | &lt;code class="paramref"&gt;key&lt;/code&gt; is &lt;a href="https://learn.microsoft.com/dotnet/csharp/language-reference/keywords/null"&gt;null&lt;/a&gt;. |

<a id="E2E_ServiceValues_GetEnumerator_"></a>
<a id="E2E_ServiceValues_GetEnumerator"></a>

### GetEnumerator()


```csharp
public IEnumerator<KeyValuePair<string, object>> GetEnumerator()
```


Returns an enumerator that iterates through the collection.

**Returns:** [IEnumerator&lt;KeyValuePair&lt;string, object&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ienumerator-1) — An enumerator that can be used to iterate through the collection.

<a id="E2E_ServiceValues_Get_"></a>
<a id="E2E_ServiceValues_Get__1_System_String_"></a>

### `Get<TValue>(string)`


```csharp
public TValue Get<TValue>(string name) where TValue : class
```


The value service &lt;code class="paramref"&gt;name&lt;/code&gt; yielded, as the type its `DefineService` yields.

**Type parameters**

| Name | Description |
| --- | --- |
| `TValue` |  |

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `name` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** `TValue`

**Exceptions**

| Type | Condition |
| --- | --- |
| [KeyNotFoundException](https://learn.microsoft.com/dotnet/api/system.collections.generic.keynotfoundexception) | No service has that name. |

<a id="E2E_ServiceValues_TryGetValue_"></a>
<a id="E2E_ServiceValues_TryGetValue_System_String_System_Object__"></a>

### TryGetValue(string, out object)


```csharp
public bool TryGetValue(string key, out object value)
```


Gets the value that is associated with the specified key.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `key` | [string](https://learn.microsoft.com/dotnet/api/system.string) | The key to locate. |
| `value` | [object](https://learn.microsoft.com/dotnet/api/system.object) | When this method returns, the value associated with the specified key, if the key is found; otherwise, the default value for the type of the &lt;code class="paramref"&gt;value&lt;/code&gt; parameter. This parameter is passed uninitialized. |

**Returns:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean) — &lt;a href="https://learn.microsoft.com/dotnet/csharp/language-reference/builtin-types/bool"&gt;true&lt;/a&gt; if the object that implements the `IReadOnlyDictionary&lt;T&gt;` interface contains an element that has the specified key; otherwise, &lt;a href="https://learn.microsoft.com/dotnet/csharp/language-reference/builtin-types/bool"&gt;false&lt;/a&gt;.

**Exceptions**

| Type | Condition |
| --- | --- |
| [ArgumentNullException](https://learn.microsoft.com/dotnet/api/system.argumentnullexception) | &lt;code class="paramref"&gt;key&lt;/code&gt; is &lt;a href="https://learn.microsoft.com/dotnet/csharp/language-reference/keywords/null"&gt;null&lt;/a&gt;. |
