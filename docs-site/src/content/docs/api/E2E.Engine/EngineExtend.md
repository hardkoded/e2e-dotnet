---
title: "EngineExtend"
description: "Helpers an engine's Extend builds its members with: none needs a handle or an attempt, since each reads what it needs off the screen it is given. Upstream's..."
editUrl: false
prev: false
next: false
sidebar:
  label: "EngineExtend"
  hidden: true
---

<a id="E2E_Engine_EngineExtend"></a>

Namespace: [E2E.Engine](/api/E2E.Engine/)


```csharp
public static class EngineExtend
```


Helpers an engine's [Extend](/api/E2E.Engine/EngineSessionHandle/#E2E_Engine_EngineSessionHandle_Extend) builds its members with: none needs a handle or an attempt, since each reads what
it needs off the screen it is given. Upstream's `engine/extend.ts`. .NET-only holder name: C# has no free functions.

**Inheritance:** [object](https://learn.microsoft.com/dotnet/api/system.object)

[View source](https://github.com/hardkoded/e2e-dotnet/blob/main/src/E2E/Engine/EngineExtend.cs)

## Methods

<a id="E2E_Engine_EngineExtend_CustomLocator_"></a>
<a id="E2E_Engine_EngineExtend_CustomLocator_E2E_Screen_E2E_LocatorExpression_E2E_Engine_CustomLocatorOptions_"></a>

### CustomLocator(Screen, LocatorExpression, CustomLocatorOptions?)


```csharp
public static Locator CustomLocator(Screen screen, LocatorExpression expression, CustomLocatorOptions? options = null)
```


A locator for an engine's own query (a `custom` node), on `screen`: through the screen's scope when it is a scoped
one (`ScopeScreen`). With [Within](/api/E2E.Engine/CustomLocatorOptions/#E2E_Engine_CustomLocatorOptions_Within), within that locator instead, checked as a locator passed
to `screen` is. Upstream's `customLocator`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `screen` | [Screen](/api/E2E/Screen/) |  |
| `expression` | [LocatorExpression](/api/E2E/LocatorExpression/) |  |
| `options` | [CustomLocatorOptions](/api/E2E.Engine/CustomLocatorOptions/) |  |

**Returns:** [Locator](/api/E2E/Locator/)

**Exceptions**

| Type | Condition |
| --- | --- |
| [TestException](/api/E2E/TestException/) | `INVALID_LOCATOR`: the [Within](/api/E2E.Engine/CustomLocatorOptions/#E2E_Engine_CustomLocatorOptions_Within) locator belongs to another screen or another engine session. |

<a id="E2E_Engine_EngineExtend_Expectable_"></a>
<a id="E2E_Engine_EngineExtend_Expectable__1___0_System_Func_System_Object__"></a>

### `Expectable<T>(T, Func<object>)`


```csharp
public static T Expectable<T>(T target, Func<object> matchers) where T : class
```


Attaches an expectation surface to an extension member, so the harness's `expect(member)` returns it. `matchers`
runs on the first read, once. Upstream's `expectable`.

**Type parameters**

| Name | Description |
| --- | --- |
| `T` |  |

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `target` | `T` |  |
| `matchers` | [Func&lt;object&gt;](https://learn.microsoft.com/dotnet/api/system.func-1) |  |

**Returns:** `T` — `target`.

<a id="E2E_Engine_EngineExtend_ScopeScreen_"></a>
<a id="E2E_Engine_EngineExtend_ScopeScreen_E2E_Screen_System_Func_E2E_LocatorExpression_E2E_LocatorExpression__"></a>

### `ScopeScreen(Screen, Func<LocatorExpression, LocatorExpression>)`


```csharp
public static Screen ScopeScreen(Screen screen, Func<LocatorExpression, LocatorExpression> wrap)
```


A screen whose every query is wrapped by `wrap`, such as a query inside a nested document or a WebView, on top of
whatever scope `screen` has. Upstream's `scopeScreen`.

**Parameters**

| Name | Type | Description |
| --- | --- | --- |
| `screen` | [Screen](/api/E2E/Screen/) |  |
| `wrap` | [Func&lt;LocatorExpression, LocatorExpression&gt;](https://learn.microsoft.com/dotnet/api/system.func-2) |  |

**Returns:** [Screen](/api/E2E/Screen/)
