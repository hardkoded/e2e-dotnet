---
title: "Headers"
description: "The response headers of a Response (Fetch's Headers): lower-cased names, several values of one name joined with , , and each set-cookie value kept apart."
editUrl: false
prev: false
next: false
sidebar:
  label: "Headers"
  hidden: true
---

<a id="E2E_Headers"></a>

Namespace: [E2E](/api/E2E/)


```csharp
public sealed class Headers : IEnumerable<KeyValuePair<string, string>>, IEnumerable
```


The response headers of a [Response](/api/E2E/Response/) (Fetch's `Headers`): lower-cased names, several values of one name joined with
`, `, and each `set-cookie` value kept apart.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

**Implements:** [IEnumerable&lt;KeyValuePair&lt;string, string&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ienumerable-1), [IEnumerable](https://learn.microsoft.com/dotnet/api/system.collections.ienumerable)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Run/Response.cs)

## Methods

<a id="E2E_Headers_Get_"></a>
<a id="E2E_Headers_Get_System_String_"></a>

### Get(string)


```csharp
public string? Get(string name)
```


The value of `name` (case-insensitive), several values joined with `, `; `null` when the response has none.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `name` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [string](https://learn.microsoft.com/dotnet/api/system.string)

<a id="E2E_Headers_GetEnumerator_"></a>
<a id="E2E_Headers_GetEnumerator"></a>

### GetEnumerator()


```csharp
public IEnumerator<KeyValuePair<string, string>> GetEnumerator()
```


Each header by its lower-cased name, in name order. A `set-cookie` value is its own entry.

**Returns:** [IEnumerator&lt;KeyValuePair&lt;string, string&gt;&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ienumerator-1)

<a id="E2E_Headers_GetSetCookie_"></a>
<a id="E2E_Headers_GetSetCookie"></a>

### GetSetCookie()


```csharp
public IReadOnlyList<string> GetSetCookie()
```


The `set-cookie` values, one per header (upstream's `getSetCookie()`).

**Returns:** [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)

<a id="E2E_Headers_Has_"></a>
<a id="E2E_Headers_Has_System_String_"></a>

### Has(string)


```csharp
public bool Has(string name)
```


Whether the response has a header called `name`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `name` | [string](https://learn.microsoft.com/dotnet/api/system.string) |  |

**Returns:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)
