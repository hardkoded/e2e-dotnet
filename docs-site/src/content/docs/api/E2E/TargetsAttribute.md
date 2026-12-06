---
title: "TargetsAttribute"
description: "Runs a test, or every test in a class, only on the config's targets of these names (upstream's targets option of test and describe). On any other target the..."
editUrl: false
prev: false
next: false
sidebar:
  label: "TargetsAttribute"
  hidden: true
---

<a id="E2E_TargetsAttribute"></a>

Namespace: [E2E](/api/E2E/)


```csharp
[AttributeUsage(AttributeTargets.Class|AttributeTargets.Method, AllowMultiple = false, Inherited = false)]
public sealed class TargetsAttribute : Attribute
```


Runs a test, or every test in a class, only on the config's targets of these names (upstream's `targets` option of `test` and
`describe`). On any other target the test is skipped with the cause `target-unavailable`. The closest one wins: the method, then the
class, then an enclosing or base class. An empty or repeated list, or a name the config does not declare, is a `COLLECTION_ERROR`, and so is
one on a test, or on a class, inside a `[Serial]` class: set it on the serial class or a class around it.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [Attribute](https://learn.microsoft.com/dotnet/api/system.attribute)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Run/TargetsAttribute.cs)

## Constructors

<a id="E2E_TargetsAttribute__ctor_"></a>
<a id="E2E_TargetsAttribute__ctor_System_String___"></a>

### TargetsAttribute(params string[])


```csharp
public TargetsAttribute(params string[] names)
```


Runs a test, or every test in a class, only on the config's targets of these names (upstream's `targets` option of `test` and
`describe`). On any other target the test is skipped with the cause `target-unavailable`. The closest one wins: the method, then the
class, then an enclosing or base class. An empty or repeated list, or a name the config does not declare, is a `COLLECTION_ERROR`, and so is
one on a test, or on a class, inside a `[Serial]` class: set it on the serial class or a class around it.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `names` | [string\[\]](https://learn.microsoft.com/dotnet/api/system.string) |  |

## Properties

<a id="E2E_TargetsAttribute_Names_"></a>
<a id="E2E_TargetsAttribute_Names"></a>

### Names


```csharp
public IReadOnlyList<string> Names { get; }
```


The target names as written; checked at collection, not here, so a bad list is a `COLLECTION_ERROR` of the run.

**Value:** [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)
