---
title: "E2ESessionsAttribute"
description: "Lists the saved sessions a test starts more contexts from, with context.create({ session }), beside the one of E2ESessionAttribute. Upstream's sessions opti..."
editUrl: false
prev: false
next: false
sidebar:
  label: "E2ESessionsAttribute"
  hidden: true
---

<a id="E2E_E2ESessionsAttribute"></a>

Namespace: [E2E](/api/E2E/)


```csharp
[AttributeUsage(AttributeTargets.Class|AttributeTargets.Method, AllowMultiple = false, Inherited = false)]
public sealed class E2ESessionsAttribute : Attribute
```


Lists the saved sessions a test starts more contexts from, with `context.create({ session })`, beside the one of [E2ESessionAttribute](/api/E2E/E2ESessionAttribute/). Upstream's `sessions` option of `test` and `describe`. Each name is one a setup test saves; the setup tests run before the test, as they do for [E2ESessionAttribute](/api/E2E/E2ESessionAttribute/). The closest attribute wins, whole: the method's list replaces the class's, and an empty list on a method names none. A method of a `[Serial]` class cannot take its own list, which belongs to the group's unit. .NET-only name, as the port has no `test()` options object.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [Attribute](https://learn.microsoft.com/dotnet/api/system.attribute)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Run/SessionAttributes.cs)

## Constructors

<a id="E2E_E2ESessionsAttribute__ctor_"></a>
<a id="E2E_E2ESessionsAttribute__ctor_System_String___"></a>

### E2ESessionsAttribute(params string[])


```csharp
public E2ESessionsAttribute(params string[] names)
```


Lists the saved sessions a test starts more contexts from, with `context.create({ session })`, beside the one of [E2ESessionAttribute](/api/E2E/E2ESessionAttribute/). Upstream's `sessions` option of `test` and `describe`. Each name is one a setup test saves; the setup tests run before the test, as they do for [E2ESessionAttribute](/api/E2E/E2ESessionAttribute/). The closest attribute wins, whole: the method's list replaces the class's, and an empty list on a method names none. A method of a `[Serial]` class cannot take its own list, which belongs to the group's unit. .NET-only name, as the port has no `test()` options object.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `names` | [string](https://learn.microsoft.com/dotnet/api/system.string)[] |  |

## Properties

<a id="E2E_E2ESessionsAttribute_Names_"></a>
<a id="E2E_E2ESessionsAttribute_Names"></a>

### Names


```csharp
public IReadOnlyList<string> Names { get; }
```


The names of the sessions, as the setup tests save them.

**Value:** [IReadOnlyList](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)<[string](https://learn.microsoft.com/dotnet/api/system.string)>
