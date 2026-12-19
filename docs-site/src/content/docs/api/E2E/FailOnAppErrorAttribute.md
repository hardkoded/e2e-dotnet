---
title: "FailOnAppErrorAttribute"
description: "Fails a test when the app threw an error nothing caught while it ran, in place of the config's and target's failOnAppError (upstream's failOnAppError option..."
editUrl: false
prev: false
next: false
sidebar:
  label: "FailOnAppErrorAttribute"
  hidden: true
---

<a id="E2E_FailOnAppErrorAttribute"></a>

Namespace: [E2E](/api/E2E/)


```csharp
[AttributeUsage(AttributeTargets.Class|AttributeTargets.Method, AllowMultiple = false, Inherited = false)]
public sealed class FailOnAppErrorAttribute : Attribute
```


Fails a test when the app threw an error nothing caught while it ran, in place of the config's and target's `failOnAppError`
(upstream's `failOnAppError` option of `test` and `describe`). The innermost one wins, and each member of a
`[Serial]` group keeps its own. With no argument it is on; `[FailOnAppError(false)]` turns it off for the test or class.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object) → [Attribute](https://learn.microsoft.com/dotnet/api/system.attribute)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Run/FailOnAppErrorAttribute.cs)

## Constructors

<a id="E2E_FailOnAppErrorAttribute__ctor_"></a>
<a id="E2E_FailOnAppErrorAttribute__ctor_System_Boolean_"></a>

### FailOnAppErrorAttribute(bool)


```csharp
public FailOnAppErrorAttribute(bool value = true)
```


Fails a test when the app threw an error nothing caught while it ran, in place of the config's and target's `failOnAppError`
(upstream's `failOnAppError` option of `test` and `describe`). The innermost one wins, and each member of a
`[Serial]` group keeps its own. With no argument it is on; `[FailOnAppError(false)]` turns it off for the test or class.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `value` | [bool](https://learn.microsoft.com/dotnet/api/system.boolean) |  |

## Properties

<a id="E2E_FailOnAppErrorAttribute_Value_"></a>
<a id="E2E_FailOnAppErrorAttribute_Value"></a>

### Value


```csharp
public bool Value { get; }
```


Whether the test fails on the app's uncaught errors.

**Value:** [bool](https://learn.microsoft.com/dotnet/api/system.boolean)
