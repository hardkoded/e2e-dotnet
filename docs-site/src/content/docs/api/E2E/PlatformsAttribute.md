---
title: "PlatformsAttribute"
description: "Runs a test, or every test in a class, only on targets of these platforms (upstream's platforms option of test and describe). On any other target the test is..."
editUrl: false
prev: false
next: false
sidebar:
  label: "PlatformsAttribute"
  hidden: true
---

<a id="E2E_PlatformsAttribute"></a>

Namespace: [E2E](/api/E2E/)


```csharp
[AttributeUsage(AttributeTargets.Class|AttributeTargets.Method, AllowMultiple = false, Inherited = false)]
public sealed class PlatformsAttribute : Attribute
```


Runs a test, or every test in a class, only on targets of these platforms (upstream's `platforms` option of `test` and `describe`).
On any other target the test is skipped with the cause `platform-unavailable`. The closest one wins, and it is refused inside a
`[Serial]` class, as [TargetsAttribute](/api/E2E/TargetsAttribute/) is.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [Attribute](https://learn.microsoft.com/dotnet/api/system.attribute)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Run/PlatformsAttribute.cs)

## Constructors

<a id="E2E_PlatformsAttribute__ctor_"></a>
<a id="E2E_PlatformsAttribute__ctor_System_String___"></a>

### PlatformsAttribute(params string[])


```csharp
public PlatformsAttribute(params string[] names)
```


Runs a test, or every test in a class, only on targets of these platforms (upstream's `platforms` option of `test` and `describe`).
On any other target the test is skipped with the cause `platform-unavailable`. The closest one wins, and it is refused inside a
`[Serial]` class, as [TargetsAttribute](/api/E2E/TargetsAttribute/) is.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `names` | [string\[\]](https://learn.microsoft.com/dotnet/api/system.string) |  |

## Properties

<a id="E2E_PlatformsAttribute_Names_"></a>
<a id="E2E_PlatformsAttribute_Names"></a>

### Names


```csharp
public IReadOnlyList<string> Names { get; }
```


The platform names as written; checked at collection.

**Value:** [IReadOnlyList&lt;string&gt;](https://learn.microsoft.com/dotnet/api/system.collections.generic.ireadonlylist-1)
